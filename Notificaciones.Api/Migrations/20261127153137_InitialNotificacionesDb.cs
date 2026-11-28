using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Notificaciones.Api.Migrations
{
    /// <inheritdoc />
    public partial class InitialNotificacionesDb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EnviosCorreo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Destinatario = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    TipoNotificacion = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Asunto = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    MensajeError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FechaIntentoUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnviosCorreo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Plantillas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Codigo = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    AsuntoPredeterminado = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CuerpoHtml = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Activa = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Plantillas", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "Plantillas",
                columns: new[] { "Id", "Activa", "AsuntoPredeterminado", "Codigo", "CuerpoHtml" },
                values: new object[,]
                {
                    { 1, true, "Bienvenido al Sistema Comercial Distribuido", "BIENVENIDA", "<h2>¡Hola {{Nombre}}!</h2><p>Tu cuenta ha sido registrada exitosamente con el rol <strong>Cliente</strong>.</p><p>Ya puedes iniciar sesión y gestionar tu perfil de forma segura.</p>" },
                    { 2, true, "Recuperación de contraseña - Sistema Comercial", "RECUPERACION", "<h2>Solicitud de restablecimiento de contraseña</h2><p>Hola {{Nombre}},</p><p>Recibimos una solicitud para restablecer tu contraseña. Este enlace es de un solo uso y tiene vigencia limitada:</p><p><a href=\"{{Enlace}}\" style=\"display:inline-block;padding:10px 18px;background:#0d6efd;color:#ffffff;text-decoration:none;border-radius:6px;\">Restablecer contraseña</a></p><p>Si no solicitaste este cambio, ignora este correo.</p>" },
                    { 3, true, "Aviso de modificación de perfil", "PERFIL_ACTUALIZADO", "<h2>Perfil actualizado</h2><p>Hola {{Nombre}},</p><p>Te informamos que tus datos personales fueron actualizados el {{Fecha}} (UTC).</p><p>Campos modificados: {{Detalle}}.</p><p>Si no reconoces esta actividad, cambia tu contraseña inmediatamente.</p>" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_EnviosCorreo_FechaIntentoUtc",
                table: "EnviosCorreo",
                column: "FechaIntentoUtc");

            migrationBuilder.CreateIndex(
                name: "IX_EnviosCorreo_UsuarioId",
                table: "EnviosCorreo",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Plantillas_Codigo",
                table: "Plantillas",
                column: "Codigo",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EnviosCorreo");

            migrationBuilder.DropTable(
                name: "Plantillas");
        }
    }
}
