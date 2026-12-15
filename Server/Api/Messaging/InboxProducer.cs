// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text;
using Gaeco.Schema2Graph.Api.Options;
using Confluent.Kafka;
using Gaeco.Graph.Contracts;
using Microsoft.Extensions.Options;

namespace Gaeco.Schema2Graph.Api.Messaging;

/// <summary>Sends batches into the app's inbox <c>ekkodale.gaeco.graph.inbox.app-schema2graph</c>.</summary>
public interface IInboxWriter
{
    /// <summary>
    /// Sends one batch as one Kafka transaction: the events in order, then <paramref name="completed"/>,
    /// then the commit. On a failure before the commit nothing of the batch is visible.
    /// </summary>
    Task SendAsync(IReadOnlyList<InboxEvent> events, BatchCompleted completed, CancellationToken cancellationToken);
}

/// <summary>What the writer is sending, for the progress hub.</summary>
/// <param name="Pending">Events of the batch on their way; 0 when idle.</param>
/// <param name="Sent">Events of the batch the broker acknowledged; the size of the last batch once idle.</param>
/// <param name="Source">The source of the batch being sent or sent last.</param>
/// <param name="Retrying">True while the broker cannot be reached.</param>
public sealed record InboxSendStatus(long Pending, long Sent, string? Source, bool Retrying);

/// <summary>
/// <see cref="IInboxWriter"/> over a transactional producer with the fixed <c>transactional.id</c>
/// <c>app-schema2graph.plants</c>: one batch, one Kafka transaction, its <see cref="BatchCompleted"/> last.
/// </summary>
/// <remarks>
/// One batch at a time. A failure before the commit aborts the transaction, so nothing of the batch is
/// visible. A commit that fails with a retriable error is requested again; one that requires an abort
/// aborts. A fatal error replaces the producer for the next batch, whose <c>InitTransactions</c> ends
/// what the old one left open. Sending a snapshot batch again is harmless: it states the same
/// complete state.
/// </remarks>
public sealed class InboxProducer : IInboxWriter, IDisposable
{
    public const string TransactionalIdPurpose = "plants";

    private const int MaxCommitAttempts = 5;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private readonly ProducerConfig _config;
    private readonly string _clientId;
    private readonly KafkaConnectionLog _connection;
    private readonly ILogger<InboxProducer> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IProducer<string, byte[]>? _producer;

    public InboxProducer(IOptions<KafkaOptions> options, ILogger<InboxProducer> logger)
    {
        var kafka = options.Value;
        _clientId = kafka.ClientId ?? string.Empty;
        _logger = logger;
        _config = new ProducerConfig
        {
            BootstrapServers = kafka.Address,
            TransactionalId = kafka.TransactionalId(TransactionalIdPurpose),
            TransactionTimeoutMs = (int)TimeSpan.FromMinutes(5).TotalMilliseconds,
            AllowAutoCreateTopics = false,
            CompressionType = CompressionType.Zstd,
            MessageMaxBytes = GraphJson.MaxMessageBytes,
            QueueBufferingMaxKbytes = 4 * 1024,
        };
        kafka.ApplyLogin(_config);
        _connection = new KafkaConnectionLog(logger, _config.TransactionalId);
        Topic = GraphTopics.Inbox(_clientId);
    }

    /// <summary>The app's inbox. The PluginHost creates it; the producer never does.</summary>
    public string Topic { get; }

    /// <summary>The batch being sent or sent last.</summary>
    public InboxSendStatus Status { get; private set; } = new(0, 0, null, false);

    /// <summary>Raised after <see cref="Status"/> changed; a handler returns at once and does not throw.</summary>
    public event EventHandler? Changed;

    private void Report(InboxSendStatus status)
    {
        if (status == Status)
            return;
        Status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Creates the producer and initializes its transactions, unless done already.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await Task.Run(Producer, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SendAsync(IReadOnlyList<InboxEvent> events, BatchCompleted completed, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Report(new InboxSendStatus(events.Count, 0, completed.Source, false));
            var producer = await Task.Run(Producer, cancellationToken);
            try
            {
                producer.BeginTransaction();
                var sent = 0;
                var deliveries = events.Select(e => producer.ProduceAsync(Topic, Message(e), cancellationToken)
                    .ContinueWith(t =>
                    {
                        if (t.IsCompletedSuccessfully)
                            Report(Status with { Pending = events.Count - Interlocked.Increment(ref sent), Sent = Volatile.Read(ref sent) });
                        return t;
                    }, TaskScheduler.Default).Unwrap()).ToList();
                await Task.WhenAll(deliveries);
                await producer.ProduceAsync(Topic, Message(completed), CancellationToken.None);
                _connection.Reachable();
            }
            catch (Exception exception)
            {
                Abort(producer, exception);
                Report(new InboxSendStatus(0, 0, completed.Source, false));
                throw;
            }

            await CommitAsync(producer);
            Report(new InboxSendStatus(0, events.Count, completed.Source, false));
            _logger.LogInformation("Sent batch {BatchId}: {Count} change(s) for use case {UseCase} to {Topic}.",
                completed.BatchId, events.Count, completed.UseCaseId, Topic);
        }
        finally
        {
            _gate.Release();
        }
    }

    private IProducer<string, byte[]> Producer()
    {
        if (_producer is { } existing)
            return existing;

        var producer = new ProducerBuilder<string, byte[]>(_config)
            .SetLogHandler(_connection.OnLog)
            .SetErrorHandler((client, error) =>
            {
                _connection.OnError(client, error);
                if (Status.Pending > 0)
                    Report(Status with { Retrying = true });
            })
            .Build();
        try
        {
            producer.InitTransactions(RequestTimeout);
            _connection.Reachable();
        }
        catch
        {
            producer.Dispose();
            throw;
        }

        _logger.LogInformation("Inbox producer {TransactionalId} is ready for {Topic}.", _config.TransactionalId, Topic);
        return _producer = producer;
    }

    private async Task CommitAsync(IProducer<string, byte[]> producer)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await Task.Run(() => producer.CommitTransaction(RequestTimeout), CancellationToken.None);
                _connection.Reachable();
                return;
            }
            catch (KafkaRetriableException) when (attempt < MaxCommitAttempts)
            {
                // The commit may be under way: ask again.
                await Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None);
            }
            catch (KafkaException exception) when (exception is KafkaTxnRequiresAbortException || !exception.Error.IsFatal)
            {
                Abort(producer, exception);
                throw;
            }
            catch
            {
                // Fatal (e.g. fenced): the outcome is unknown. The next batch builds a new producer.
                Drop(producer);
                throw;
            }
        }
    }

    private void Abort(IProducer<string, byte[]> producer, Exception cause)
    {
        if (cause is KafkaException { Error.IsFatal: true })
        {
            Drop(producer);
            return;
        }

        try
        {
            producer.AbortTransaction(RequestTimeout);
        }
        catch (KafkaException exception)
        {
            _logger.LogWarning(exception, "Aborting the batch failed; the next batch starts a new producer.");
            Drop(producer);
        }
    }

    private void Drop(IProducer<string, byte[]> producer)
    {
        _producer = null;
        producer.Dispose();
    }

    /// <summary>One inbox event: the CloudEvents headers, the key and the JSON body.</summary>
    private Message<string, byte[]> Message(InboxEvent inboxEvent)
    {
        var headers = new Headers();
        foreach (var (name, value) in GraphHeaders.Create(GraphEventTypes.Of(inboxEvent), _clientId))
            headers.Add(name, Encoding.UTF8.GetBytes(value));
        return new Message<string, byte[]>
        {
            Key = GraphKeys.ForInbox(_clientId, inboxEvent),
            Value = GraphJson.SerializeToUtf8Bytes(inboxEvent),
            Headers = headers,
        };
    }

    public void Dispose()
    {
        _producer?.Dispose();
        _producer = null;
    }
}

/// <summary>
/// Initializes the <see cref="InboxProducer"/> when the service starts: that aborts a transaction a
/// crashed instance left open, which would hold back the inbox. A failure (e.g. while the client does
/// not exist in Keycloak yet) is tried again every 10 s until it works; a batch meanwhile initializes it as well.
/// </summary>
public sealed class InboxProducerStart(InboxProducer producer, ILogger<InboxProducerStart> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await producer.InitializeAsync(stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Initializing the inbox producer failed; trying again in 10 s.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
