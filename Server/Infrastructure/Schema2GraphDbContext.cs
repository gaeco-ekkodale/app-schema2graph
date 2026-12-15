// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Graph.Projection;
using Gaeco.UseCase.Projection;
using Gaeco.Schema2Graph.Domain.Models;
using Microsoft.EntityFrameworkCore;

namespace Gaeco.Schema2Graph.Infrastructure;

public class Schema2GraphDbContext(DbContextOptions<Schema2GraphDbContext> options) : DbContext(options)
{
    public DbSet<ConsumerCheckpoint> ConsumerCheckpoints => Set<ConsumerCheckpoint>();

    public DbSet<IfcFile> IfcFiles => Set<IfcFile>();

    public DbSet<PlantImport> Plants => Set<PlantImport>();

    public DbSet<PlantNode> PlantNodes => Set<PlantNode>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // The state topics of the assigned use cases, kept by Gaeco.Graph.Projection; their names by Gaeco.UseCase.Projection.
        modelBuilder.ApplyGraphProjection(tablePrefix: "graph_");
        modelBuilder.ApplyUseCaseProjection(tablePrefix: "usecase_");

        var checkpoint = modelBuilder.Entity<ConsumerCheckpoint>();
        checkpoint.ToTable("consumer_checkpoint");
        checkpoint.HasKey(c => new { c.ConsumerGroup, c.Topic, c.Partition });
        checkpoint.Property(c => c.ConsumerGroup).HasColumnName("consumer_group");
        checkpoint.Property(c => c.Topic).HasColumnName("topic");
        checkpoint.Property(c => c.Partition).HasColumnName("partition");
        checkpoint.Property(c => c.NextOffset).HasColumnName("next_offset");
        checkpoint.Property(c => c.UpdatedAt).HasColumnName("updated_at");

        var file = modelBuilder.Entity<IfcFile>();
        file.ToTable("ifc_file");
        file.HasKey(f => f.Id);
        file.Property(f => f.Id).HasColumnName("id");
        file.Property(f => f.UseCaseId).HasColumnName("use_case_id");
        file.Property(f => f.BuildingNodeId).HasColumnName("building_node_id");
        file.Property(f => f.Name).HasColumnName("name");
        file.Property(f => f.Trade).HasColumnName("trade");
        file.Property(f => f.Bucket).HasColumnName("bucket");
        file.Property(f => f.ObjectKey).HasColumnName("object_key");
        file.Property(f => f.UpdatedAt).HasColumnName("updated_at");
        file.HasIndex(f => f.BuildingNodeId);

        var plant = modelBuilder.Entity<PlantImport>();
        plant.ToTable("plant_import");
        plant.HasKey(p => p.Id);
        plant.Property(p => p.Id).HasColumnName("id");
        plant.Property(p => p.PlantKey).HasColumnName("plant_key").IsRequired();
        plant.Property(p => p.Name).HasColumnName("name");
        plant.Property(p => p.PdfFileName).HasColumnName("pdf_file_name");
        plant.Property(p => p.Pdf).HasColumnName("pdf");
        plant.Property(p => p.PdfInfoJson).HasColumnName("pdf_info").HasColumnType("jsonb");
        plant.Property(p => p.DrawioFileName).HasColumnName("drawio_file_name");
        plant.Property(p => p.Drawio).HasColumnName("drawio");
        plant.Property(p => p.DrawioSha256).HasColumnName("drawio_sha256");
        plant.Property(p => p.OverridesJson).HasColumnName("overrides").HasColumnType("jsonb");
        plant.Property(p => p.IgnoredDataPointsJson).HasColumnName("ignored_data_points").HasColumnType("jsonb").HasDefaultValue("[]");
        plant.Property(p => p.IgnoredNote).HasColumnName("ignored_note");
        plant.Property(p => p.UseCaseId).HasColumnName("use_case_id");
        plant.Property(p => p.LocationNodeId).HasColumnName("location_node_id");
        plant.Property(p => p.LocationClass).HasColumnName("location_class");
        plant.Property(p => p.LocationName).HasColumnName("location_name");
        plant.Property(p => p.WrittenJson).HasColumnName("written").HasColumnType("jsonb");
        plant.Property(p => p.BactwinLinksJson).HasColumnName("bactwin_links").HasColumnType("jsonb");
        plant.Property(p => p.Actor).HasColumnName("actor");
        plant.Property(p => p.CreatedAt).HasColumnName("created_at");
        plant.Property(p => p.UpdatedAt).HasColumnName("updated_at");
        plant.Property(p => p.WrittenAt).HasColumnName("written_at");
        plant.Property(p => p.LastBatchId).HasColumnName("last_batch_id");
        plant.Property(p => p.BactwinBatchId).HasColumnName("bactwin_batch_id");
        plant.Property(p => p.LastEventCount).HasColumnName("last_event_count");
        plant.Property(p => p.LastError).HasColumnName("last_error");
        // one written import per plant key; drafts with the same key may coexist
        plant.HasIndex(p => p.PlantKey).IsUnique().HasFilter("written_at IS NOT NULL");

        var plantNode = modelBuilder.Entity<PlantNode>();
        plantNode.ToTable("plant_node");
        plantNode.HasKey(n => n.NodeId);
        plantNode.Property(n => n.NodeId).HasColumnName("node_id");
        plantNode.Property(n => n.PlantId).HasColumnName("plant_id");
        plantNode.Property(n => n.ElementKey).HasColumnName("element_key");
        plantNode.Property(n => n.Path).HasColumnName("path");
        plantNode.Property(n => n.ClassIri).HasColumnName("class_iri");
        plantNode.Property(n => n.Role).HasColumnName("role");
        plantNode.HasIndex(n => n.PlantId);
    }
}
