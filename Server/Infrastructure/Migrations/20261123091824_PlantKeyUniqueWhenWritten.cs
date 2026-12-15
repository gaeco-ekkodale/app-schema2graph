// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gaeco.Schema2Graph.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlantKeyUniqueWhenWritten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_plant_import_plant_key",
                table: "plant_import");

            migrationBuilder.CreateIndex(
                name: "IX_plant_import_plant_key",
                table: "plant_import",
                column: "plant_key",
                unique: true,
                filter: "written_at IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_plant_import_plant_key",
                table: "plant_import");

            migrationBuilder.CreateIndex(
                name: "IX_plant_import_plant_key",
                table: "plant_import",
                column: "plant_key");
        }
    }
}
