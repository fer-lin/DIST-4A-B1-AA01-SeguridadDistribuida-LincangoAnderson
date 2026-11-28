using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Usuarios.Api.Migrations
{
    /// <inheritdoc />
    public partial class InitialUsuariosDb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Perfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NombreCompleto = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Correo = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Telefono = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Direccion = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    Ciudad = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    FechaCreacionUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FechaActualizacionUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Perfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HistorialCambiosPerfil",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PerfilUsuarioId = table.Column<int>(type: "int", nullable: false),
                    UsuarioId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ModificadoPorUsuarioId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CamposModificados = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    FechaCambioUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistorialCambiosPerfil", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HistorialCambiosPerfil_Perfiles_PerfilUsuarioId",
                        column: x => x.PerfilUsuarioId,
                        principalTable: "Perfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HistorialCambiosPerfil_PerfilUsuarioId",
                table: "HistorialCambiosPerfil",
                column: "PerfilUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_HistorialCambiosPerfil_UsuarioId",
                table: "HistorialCambiosPerfil",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Perfiles_Correo",
                table: "Perfiles",
                column: "Correo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Perfiles_UsuarioId",
                table: "Perfiles",
                column: "UsuarioId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HistorialCambiosPerfil");

            migrationBuilder.DropTable(
                name: "Perfiles");
        }
    }
}
