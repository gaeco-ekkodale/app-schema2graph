// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Cryptography;
using System.Text;
using Gaeco.Schema2Graph.Domain.Models;
using Gaeco.Schema2Graph.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gaeco.Schema2Graph.Infrastructure.Repositories;

public class CheckpointRepository(Schema2GraphDbContext db, TimeProvider clock) : ICheckpointRepository
{
    public async Task<IReadOnlyDictionary<(string Topic, int Partition), long>> LoadAsync(
        string consumerGroup, CancellationToken cancellationToken = default)
    {
        var rows = await db.ConsumerCheckpoints.AsNoTracking()
            .Where(c => c.ConsumerGroup == consumerGroup)
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(c => (c.Topic, c.Partition), c => c.NextOffset);
    }

    public async Task SaveAsync(string consumerGroup, string topic, int partition, long nextOffset,
        CancellationToken cancellationToken = default)
    {
        var stored = await db.ConsumerCheckpoints.FindAsync([consumerGroup, topic, partition], cancellationToken);
        if (stored is null)
        {
            stored = new ConsumerCheckpoint { ConsumerGroup = consumerGroup, Topic = topic, Partition = partition };
            db.ConsumerCheckpoints.Add(stored);
        }

        stored.NextOffset = nextOffset;
        stored.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }
}

public class IfcFileRepository(Schema2GraphDbContext db, TimeProvider clock) : IIfcFileRepository
{
    public async Task UpsertAsync(IfcFile file, CancellationToken cancellationToken = default)
    {
        var stored = await db.IfcFiles.FindAsync([file.Id], cancellationToken);
        if (stored is null)
        {
            stored = new IfcFile { Id = file.Id };
            db.IfcFiles.Add(stored);
        }

        stored.UseCaseId = file.UseCaseId;
        stored.BuildingNodeId = file.BuildingNodeId;
        stored.Name = file.Name;
        stored.Trade = file.Trade;
        stored.Bucket = file.Bucket;
        stored.ObjectKey = file.ObjectKey;
        stored.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.IfcFiles.Where(f => f.Id == id).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<IfcFile>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.IfcFiles.AsNoTracking().ToListAsync(cancellationToken);
}

public class PlantRepository(Schema2GraphDbContext db) : IPlantRepository
{
    public async Task AddAsync(PlantImport plant, CancellationToken cancellationToken = default)
    {
        db.Plants.Add(plant);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<PlantImport?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Plants.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PlantImport>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.Plants.AsNoTracking().OrderByDescending(p => p.UpdatedAt).ToListAsync(cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => db.Plants.CountAsync(cancellationToken);

    public Task<bool> KeyInUseAsync(string plantKey, Guid exceptId, CancellationToken cancellationToken = default) =>
        db.Plants.AnyAsync(p => p.PlantKey == plantKey && p.Id != exceptId && p.WrittenAt != null, cancellationToken);

    public async Task<bool> ClaimKeyAsync(PlantImport plant, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        plant.WrittenAt = now;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            plant.WrittenAt = null;
            return false;
        }
    }

    public async Task<IAsyncDisposable?> TryLockKeyAsync(string plantKey, CancellationToken cancellationToken = default)
    {
        var key = LockKey(plantKey);
        // A session lock on a connection kept open until the release: the saves in between keep their own transactions.
        await db.Database.OpenConnectionAsync(cancellationToken);
        var locked = false;
        try
        {
            locked = await ScalarAsync(db, $"SELECT pg_try_advisory_lock({key}) AS \"Value\"", cancellationToken);
            return locked ? new KeyLock(db, key) : null;
        }
        finally
        {
            if (!locked)
                await db.Database.CloseConnectionAsync();
        }
    }

    public async Task<bool> ReloadAsync(PlantImport plant, CancellationToken cancellationToken = default)
    {
        var entry = db.Entry(plant);
        await entry.ReloadAsync(cancellationToken);
        return entry.State != EntityState.Detached;
    }

    /// <summary>The advisory lock id of a plant key: the first 8 bytes of a SHA-256.</summary>
    internal static long LockKey(string plantKey) =>
        BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes("schema2graph/plant/" + plantKey)));

    private static async Task<bool> ScalarAsync(Schema2GraphDbContext db, FormattableString sql, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<bool>(sql).ToListAsync(cancellationToken)).Single();

    private sealed class KeyLock(Schema2GraphDbContext db, long key) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await ScalarAsync(db, $"SELECT pg_advisory_unlock({key}) AS \"Value\"", CancellationToken.None);
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }

    public Task SaveAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        db.PlantNodes.RemoveRange(await db.PlantNodes.Where(n => n.PlantId == id).ToListAsync(cancellationToken));
        var plant = await db.Plants.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (plant is not null)
            db.Plants.Remove(plant);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceNodesAsync(Guid plantId, IReadOnlyList<PlantNode> nodes, CancellationToken cancellationToken = default)
    {
        var ids = nodes.Select(n => n.NodeId).ToList();
        // a node id belongs to one plant: another import of the same plant key gives way
        db.PlantNodes.RemoveRange(await db.PlantNodes.Where(n => n.PlantId == plantId || ids.Contains(n.NodeId)).ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        db.PlantNodes.AddRange(nodes);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<PlantNode?> GetNodeAsync(Guid nodeId, CancellationToken cancellationToken = default) =>
        db.PlantNodes.AsNoTracking().FirstOrDefaultAsync(n => n.NodeId == nodeId, cancellationToken);
}
