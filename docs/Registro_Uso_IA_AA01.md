# Registro de Uso de Inteligencia Artificial, Prompts y Fuentes — AA01

**Institución:** Instituto Superior Tecnológico Cordillera  
**Carrera:** Desarrollo de Software  
**Asignatura:** Aplicaciones Distribuidas — Paralelo 4A  
**Actividad:** AA01 - Actividad Autónoma (Sistema Distribuido de Autenticación y Seguridad)  
**Estudiante:** Anderson Lincango  
**Fecha:** 27 de noviembre de 2026  

---

## 1. Declaración de Uso de Herramientas de IA

Para el desarrollo de la actividad autónoma AA01 se utilizó **Antigravity (asistente de programación basado en IA)** como herramienta de apoyo para el diseño arquitectónico, generación inicial de código base, documentación técnica y estructuración de casos de prueba, aplicando verificación manual, compilación local, migraciones y pruebas funcionales reales sobre los tres microservicios.

---

## 2. Registro Detallado de Solicitudes (Prompts), Propósito y Verificaciones

| N.º | Herramienta | Solicitud realizada (resumen del prompt) | Propósito | Aportes propios y decisiones técnicas | Errores corregidos / ajustes aplicados | Verificación realizada |
|---|---|---|---|---|---|---|
| 1 | Antigravity | *"Ayúdame a hacer la actividad autónoma"* (a partir del documento `AA01_Autenticacion_Seguridad_Distribuida.pdf`). | Analizar los requisitos de AA01 y definir el alcance técnico: `.NET 10 LTS`, SQL Server LocalDB (`AuthDB`, `UsuariosDB`, `NotificacionesDB`), envío SMTP real con `MailKit` e inclusión del módulo opcional 2FA TOTP. | Selección del stack compatible con el entorno local y decisión de incorporar 2FA TOTP y tabla `HistorialCambiosPerfil`. | Validación de que no se usara RabbitMQ, Docker ni API Gateway (prohibidos en el primer bimestre). | Revisión punto por punto contra las secciones 1 a 11 de `AA01_Autenticacion_Seguridad_Distribuida.pdf`. |
| 2 | Antigravity | Diseño e implementación de los 3 microservicios independientes (`Auth.Api`, `Usuarios.Api`, `Notificaciones.Api`) con bases separadas y `IHttpClientFactory`. | Construir los tres proyectos Web API con separación estricta de `DbContext`, comunicación HTTP/JSON y autenticación interna `X-Internal-Api-Key`. | Definición de políticas de compensación en registro, protección del último administrador activo y prohibición de registrar tokens en `EnviosCorreo` o logs. | Se agregaron `IDesignTimeDbContextFactory` en los tres proyectos para permitir ejecutar migraciones EF Core sin exigir User Secrets cargados en tiempo de diseño. | Compilación completa con `dotnet build` sin errores y generación de migraciones/scripts SQL para las 3 bases de datos. |
| 3 | Antigravity | Implementación de Google OpenID Connect (validación de ID token en servidor), recuperación con correo real SMTP (`MailKit`) y 2FA TOTP. | Cumplir los flujos reales obligatorios con Google Identity y correo real, además del portal mínimo HTML (`index.html` y `reset-password.html`). | Configuración personal del proyecto de prueba en Google Cloud Console, Contraseña de Aplicación SMTP y carga local en `dotnet user-secrets` fuera del repositorio. | Se evitó la vinculación automática silenciosa de cuentas locales por correo (retornando `409 Conflict` y exigiendo vinculación explícita por `sub`) y se diferenció `TaskCanceledException` de HTTP 504. | Pruebas en navegador del botón "Ingresar con Google", verificación de correo real en bandeja de entrada y prueba de los 16 casos en Postman. |
| 4 | Antigravity | Generación de colección Postman (`.json`), entorno sin secretos, `README.md` y matriz de pruebas. | Estandarizar las 16 pruebas mínimas obligatorias y pruebas 2FA con aserciones automatizadas. | Ajuste de variables locales de correo real y credenciales en Postman sin exponer secretos en el repositorio. | Verificación de `.gitignore` y revisión de archivos JSON antes del `git push` para garantizar cero secretos publicados. | Ejecución de la colección en Postman verificando códigos HTTP (`200`, `201`, `400`, `401`, `403`, `409`, `423`, `503`). |

---

## 3. Verificaciones Personales del Estudiante antes de la Entrega

*(Marcar/evidenciar antes de exportar a PDF)*
- [ ] Proyecto de prueba creado en Google Cloud Console con URI `https://localhost:7001/api/auth/google/callback` y probado en navegador real.
- [ ] Envío de correo real probado vía SMTP (MailKit) verificando llegada del enlace de recuperación al buzón real.
- [ ] Secretos almacenados exclusivamente en `dotnet user-secrets` (verificado con búsqueda en el repositorio que no existan claves, tokens ni contraseñas reales).
- [ ] Ejecución exitosa de los 16 casos de prueba mínimos en Postman y del flujo 2FA TOTP con aplicación autenticadora.
- [ ] Repositorio nuevo en GitHub con nombre `DIST-4A-B1-AA01-SeguridadDistribuida-LincangoAnderson` y permisos de acceso verificados.

---

## 4. Fuentes y Documentación Oficial Consultada

1. Google Identity. (2025). *OpenID Connect*. Google for Developers. https://developers.google.com/identity/openid-connect/openid-connect
2. Microsoft Learn. (2025). *Google external login setup in ASP.NET Core*. Microsoft. https://learn.microsoft.com/aspnet/core/security/authentication/social/google-logins
3. Microsoft Learn. (2025). *Configure JWT bearer authentication in ASP.NET Core*. Microsoft. https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication
4. Microsoft Learn. (2025). *Make HTTP requests using IHttpClientFactory in ASP.NET Core*. Microsoft. https://learn.microsoft.com/aspnet/core/fundamentals/http-requests
5. Microsoft Learn. (2025). *Enable QR Code generation for TOTP authenticator apps in ASP.NET Core*. Microsoft. https://learn.microsoft.com/aspnet/core/security/authentication/mfa
6. MailKit Documentation. (2025). *Using MailKit SMTP Client*. https://github.com/jstedfast/MailKit
7. RFC 9110. *HTTP Semantics — Status Code Definitions (401, 403, 503, 504)*. IETF. https://www.rfc-editor.org/rfc/rfc9110
