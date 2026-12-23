using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asterion.Migrations;

/// <inheritdoc />
public partial class _20261223111450_ChannelSettingsGameVersionsSentMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SerializedGameVersionFilter",
            table: "ModrinthFollows",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SerializedGameVersionFilter",
            table: "ModrinthEntries",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "KeepUpdateMessages",
            table: "GuildSettings",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SerializedDefaultGameVersionFilter",
            table: "GuildSettings",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ChannelSettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                GuildId = table.Column<ulong>(type: "INTEGER", nullable: false),
                ChannelId = table.Column<ulong>(type: "INTEGER", nullable: false),
                ParentChannelId = table.Column<ulong>(type: "INTEGER", nullable: true),
                ReleaseFilter = table.Column<int>(type: "INTEGER", nullable: true),
                SerializedLoaderFilter = table.Column<string>(type: "TEXT", nullable: true),
                SerializedGameVersionFilter = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChannelSettings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SentMessages",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                GuildId = table.Column<ulong>(type: "INTEGER", nullable: false),
                ChannelId = table.Column<ulong>(type: "INTEGER", nullable: false),
                MessageId = table.Column<ulong>(type: "INTEGER", nullable: false),
                ProjectId = table.Column<string>(type: "TEXT", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                SentAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SentMessages", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ChannelSettings_GuildId_ChannelId",
            table: "ChannelSettings",
            columns: new[] { "GuildId", "ChannelId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ChannelSettings_GuildId_ParentChannelId",
            table: "ChannelSettings",
            columns: new[] { "GuildId", "ParentChannelId" });

        migrationBuilder.CreateIndex(
            name: "IX_ChannelSettings_ChannelId",
            table: "ChannelSettings",
            column: "ChannelId");

        migrationBuilder.CreateIndex(
            name: "IX_SentMessages_GuildId",
            table: "SentMessages",
            column: "GuildId");

        migrationBuilder.CreateIndex(
            name: "IX_SentMessages_ChannelId_ProjectId",
            table: "SentMessages",
            columns: new[] { "ChannelId", "ProjectId" });

        migrationBuilder.CreateIndex(
            name: "IX_SentMessages_SentAt",
            table: "SentMessages",
            column: "SentAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ChannelSettings");

        migrationBuilder.DropTable(
            name: "SentMessages");

        migrationBuilder.DropColumn(
            name: "SerializedGameVersionFilter",
            table: "ModrinthFollows");

        migrationBuilder.DropColumn(
            name: "SerializedGameVersionFilter",
            table: "ModrinthEntries");

        migrationBuilder.DropColumn(
            name: "KeepUpdateMessages",
            table: "GuildSettings");

        migrationBuilder.DropColumn(
            name: "SerializedDefaultGameVersionFilter",
            table: "GuildSettings");
    }
}
