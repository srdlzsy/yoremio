using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReliabilityAccountsSupportAndSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<string>(
                name: "AramaMetni",
                table: "Urunler",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "ModerasyonEngelliMi",
                table: "Urunler",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Urunler",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AramaMetni",
                table: "SaticiProfilleri",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "AskiyaAlindiMi",
                table: "SaticiProfilleri",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "SaticiProfilleri",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "OrtakAlimlar",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "DestekTalepleri",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    KullaniciId = table.Column<string>(type: "text", nullable: true),
                    Konu = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Mesaj = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Telefon = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Ekran = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    IlgiliVarlikTuru = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    IlgiliVarlikId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Durum = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    YoneticiNotu = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AlinmaTarihi = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GuncellemeTarihi = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DestekTalepleri", x => x.Id);
                });

            migrationBuilder.Sql("""
                UPDATE "Urunler" SET "AramaMetni" = lower(translate(
                    concat_ws(' ', "Adi", "Aciklama", "UretimSehir", "UretimIlce"),
                    'çğıöşüÇĞİIÖŞÜ', 'cgiosuCGIIOSU'));
                UPDATE "SaticiProfilleri" SET "AramaMetni" = lower(translate("MagazaAdi", 'çğıöşüÇĞİIÖŞÜ', 'cgiosuCGIIOSU'));
                UPDATE "SaticiProfilleri" AS s SET "AskiyaAlindiMi" = TRUE
                    WHERE NOT s."AktifMi" AND EXISTS (
                        SELECT 1 FROM "AspNetUsers" AS u WHERE u."Id" = s."KullaniciId" AND u."EmailConfirmed");
                UPDATE "Urunler" AS u SET "ModerasyonEngelliMi" = TRUE, "AktifMi" = FALSE
                FROM (
                    SELECT DISTINCT ON ("IlgiliVarlikId") "IlgiliVarlikId", "Baslik"
                    FROM "Bildirimler"
                    WHERE "IlgiliVarlikTuru" = 'Urun' AND "Tur" = 'SISTEM'
                        AND "Baslik" IN ('Ürününüz yayına alındı', 'Ürününüz moderasyonla pasife alındı')
                    ORDER BY "IlgiliVarlikId", "OlusturmaTarihi" DESC, "Id" DESC
                ) AS last_decision
                WHERE u."Id"::text = last_decision."IlgiliVarlikId"
                    AND last_decision."Baslik" = 'Ürününüz moderasyonla pasife alındı';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Urunler_AramaMetni",
                table: "Urunler",
                column: "AramaMetni")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_SaticiProfilleri_AramaMetni",
                table: "SaticiProfilleri",
                column: "AramaMetni")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_DestekTalepleri_Durum_AlinmaTarihi",
                table: "DestekTalepleri",
                columns: new[] { "Durum", "AlinmaTarihi" });

            migrationBuilder.CreateIndex(
                name: "IX_DestekTalepleri_KullaniciId_AlinmaTarihi",
                table: "DestekTalepleri",
                columns: new[] { "KullaniciId", "AlinmaTarihi" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DestekTalepleri");

            migrationBuilder.DropIndex(
                name: "IX_Urunler_AramaMetni",
                table: "Urunler");

            migrationBuilder.DropIndex(
                name: "IX_SaticiProfilleri_AramaMetni",
                table: "SaticiProfilleri");

            migrationBuilder.DropColumn(
                name: "AramaMetni",
                table: "Urunler");

            migrationBuilder.DropColumn(
                name: "ModerasyonEngelliMi",
                table: "Urunler");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Urunler");

            migrationBuilder.DropColumn(
                name: "AramaMetni",
                table: "SaticiProfilleri");

            migrationBuilder.DropColumn(
                name: "AskiyaAlindiMi",
                table: "SaticiProfilleri");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "SaticiProfilleri");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "OrtakAlimlar");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
