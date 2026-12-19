using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajEvrakSistemi.Migrations.Staj
{
    /// <inheritdoc />
    public partial class GoogleFormGonderim : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "GoogleFormGonderimUtc",
                table: "Basvurular",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GoogleFormHatasi",
                table: "Basvurular",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GoogleFormGonderimUtc",
                table: "Basvurular");

            migrationBuilder.DropColumn(
                name: "GoogleFormHatasi",
                table: "Basvurular");
        }
    }
}
