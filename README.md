# Sistema Distribuido de Autenticación y Seguridad (AA01)

**Institución:** Instituto Superior Tecnológico Cordillera — Carrera de Desarrollo de Software  
**Asignatura:** Aplicaciones Distribuidas — Paralelo 4A  
**Estudiante:** Anderson Lincango  
**Actividad:** AA01 - Actividad Autónoma (Módulo distribuido de identidad, seguridad y gestión de usuarios para el Sistema Distribuido de Gestión Comercial)  
**Stack:** ASP.NET Core Web API (.NET 10 LTS), SQL Server LocalDB, Entity Framework Core, ASP.NET Core Identity (PBKDF2), JWT Bearer, Google OpenID Connect, MailKit SMTP, `IHttpClientFactory` y 2FA TOTP (opcional).

---

## 1. Arquitectura Distribuida y Separación de Bases de Datos

Cada microservicio se ejecuta como un proceso independiente, posee sus propios controladores, su propio `DbContext` y su propia base de datos en SQL Server. **No existen claves foráneas entre bases de datos ni `DbContext` compartidos**; la correlación se realiza únicamente mediante el identificador compartido `UsuarioId`.

```mermaid
flowchart LR
    Browser["Navegador / Postman<br/>(Interfaz mínima HTML)"]
    Google["Google Identity<br/>(OpenID Connect)"]
    SMTP["Servidor SMTP Real<br/>(Gmail / MailKit)"]

    subgraph Microservicios["Microservicios ASP.NET Core Web API (.NET 10)"]
        Auth["Auth.Api<br/>https://localhost:7001"]
        Users["Usuarios.Api<br/>https://localhost:7002"]
        Notif["Notificaciones.Api<br/>https://localhost:7003"]
    end

    AuthDB[("AuthDB<br/>ASP.NET Identity<br/>Usuarios, Roles, Logins")]
    UsersDB[("UsuariosDB<br/>Perfiles<br/>HistorialCambiosPerfil")]
    NotifDB[("NotificacionesDB<br/>EnviosCorreo<br/>Plantillas")]

    Browser -->|"HTTPS / JSON + OIDC"| Auth
    Browser -->|"HTTPS + Bearer JWT"| Users
    Browser -->|"HTTPS + Bearer JWT (Admin)"| Notif

    Auth <-->|"OAuth 2.0 / OIDC<br/>(code + id_token JWKS)"| Google
    Auth -->|"IHttpClientFactory<br/>X-Internal-Api-Key"| Users
    Auth -->|"IHttpClientFactory<br/>X-Internal-Api-Key"| Notif
    Users -->|"IHttpClientFactory<br/>X-Internal-Api-Key"| Notif
    Notif -->|"SMTP STARTTLS (MailKit)"| SMTP

    Auth --- AuthDB
    Users --- UsersDB
    Notif --- NotifDB
```

| Microservicio | Puerto HTTPS | Base de Datos | Responsabilidad Principal |
|---|---|---|---|
| **Auth.Api** | `https://localhost:7001` | `AuthDB` | Registro, login local con lockout, Google OIDC, PBKDF2 (`PasswordHasher`), JWT, roles (`Cliente`/`Administrador`), recuperación de contraseña, administración y 2FA TOTP. |
| **Usuarios.Api** | `https://localhost:7002` | `UsuariosDB` | Creación interna y consulta/edición de perfiles personales con validación estricta de propietario o rol `Administrador` e historial de cambios. |
| **Notificaciones.Api** | `https://localhost:7003` | `NotificacionesDB` | Envío real de correos vía SMTP (`MailKit`) y auditoría en `EnviosCorreo` **sin almacenar contraseñas, tokens ni enlaces**. |

---

## 2. Documentación de los 6 Procesos de Negocio Distribuidos

| # | Flujo | API Iniciadora | API Receptora | Endpoint y Método | DTO / JSON Principal | Respuesta Esperada | Manejo de Errores |
|---|---|---|---|---|---|---|---|
| **1** | **Registro seguro** | `Auth.Api` | `Usuarios.Api` y `Notificaciones.Api` | `POST /api/auth/register` → `POST /api/internal/perfiles` → `POST /api/internal/notificaciones/bienvenida` | `{ nombreCompleto, correo, contrasena, confirmarContrasena, telefono?, direccion?, ciudad? }` | `201 Created` con `usuarioId`, `rol: "Cliente"`, `perfilCreado: true`. | Correo duplicado (`409`); validación (`400`). Si falla o hace timeout `Usuarios.Api`, **ejecuta compensación** eliminando la identidad pendiente en `AuthDB` y devuelve `503 Service Unavailable`. Si falla `Notificaciones.Api`, la cuenta queda consistente con `notificacionBienvenidaEnviada: false`. |
| **2** | **Inicio de sesión local** | Cliente / Postman | `Auth.Api` → `Usuarios.Api` | `POST /api/auth/login` → `GET /api/perfiles/mio` | `{ correo, contrasena }` | `200 OK` con `accessToken` (JWT HS256 con vigencia de 60 min) o `requiere2Fa: true`. `Usuarios.Api` devuelve `200 OK` con el perfil propio. | Credenciales inválidas (`401` genérico); cuenta bloqueada tras 5 fallos (`423 Locked`); cuenta deshabilitada (`403 Forbidden`); JWT ausente/vencido en `Usuarios.Api` (`401 Unauthorized`). |
| **3** | **Acceso con Google (OIDC)** | Navegador → `Auth.Api` | Google OAuth/OIDC + `Usuarios.Api` | `GET /api/auth/google/login` → `GET /api/auth/google/callback` (y `POST /api/auth/google/token`) | Scopes `openid email profile`; validación en servidor del `id_token` (firma JWKS, `iss`, `aud`, `exp`, `nonce`, `email_verified`). | Vincula por `sub` (`GoogleSubject`), asigna rol `Cliente`, crea perfil en `Usuarios.Api` (con compensación si falla) y emite **JWT propio** de `Auth.Api`. | `state`/`code` o `id_token` inválido (`401 Unauthorized`); correo ya existente en cuenta local sin vinculación previa (`409 Conflict` para impedir secuestro de cuenta). |
| **4** | **Recuperación con correo real** | `Auth.Api` | `Notificaciones.Api` → SMTP real | `POST /api/auth/forgot-password` → `POST /api/internal/notificaciones/recuperacion` → `POST /api/auth/reset-password` | Solicitud: `{ correo }`. Restablecimiento: `{ correo, token, nuevaContrasena, confirmarContrasena }`. | `200 OK` con mensaje genérico (no revela existencia de cuenta). Enlace funcional llega al buzón real; `reset-password` retorna `200 OK` y rota `SecurityStamp`. | Si `Notificaciones.Api` falla o se detiene, devuelve `503` controlado **sin exponer token ni enlace en respuesta ni logs**. Token vencido (>30 min), alterado o reutilizado retorna `400 Bad Request`. |
| **5** | **Gestión del perfil** | Cliente / Admin | `Usuarios.Api` → `Notificaciones.Api` (opcional) | `GET/PUT /api/perfiles/mio`, `GET/PUT /api/perfiles/{usuarioId}` → `POST /api/internal/notificaciones/perfil-actualizado` | `{ nombreCompleto, telefono, direccion, ciudad, enviarAvisoCorreo }` | `200 OK` con perfil actualizado y registro en `HistorialCambiosPerfil`. | Sin JWT o JWT vencido (`401`); `Cliente` consultando/editando perfil ajeno (`403 Forbidden`); no permite modificar `UsuarioId`, `Correo` ni `Rol`. |
| **6** | **Administración** | Administrador | `Auth.Api` y `Usuarios.Api` | `GET /api/admin/usuarios`, `PUT /api/admin/usuarios/{id}/rol`, `PUT /api/admin/usuarios/{id}/estado`, `GET /api/perfiles` | `{ nuevoRol: "Cliente" \| "Administrador" }` o `{ estaActivo: true \| false }` | `200 OK` con cambio persistido en `AuthDB` y aplicado al siguiente inicio de sesión. | `Cliente` intentando acceder (`403 Forbidden`); intento de deshabilitar o degradar al último `Administrador` activo (`409 Conflict`). |

---

## 3. Requisitos Previos y Configuración Segura de Secretos

> **IMPORTANTE:** Ningún secreto real (clave JWT, `ClientSecret` de Google, contraseña SMTP, clave interna entre APIs ni contraseña del administrador semilla) está guardado en el repositorio. Todo se configura localmente con **User Secrets** (o variables de entorno).

### 3.1 Requisitos instalados
- **.NET 10 SDK** (o superior compatible con `net10.0`)
- **SQL Server LocalDB** (`(localdb)\MSSQLLocalDB`)
- **Postman** (para importar la colección y entorno en `docs/postman/`)
- Proyecto de prueba en **Google Cloud Console** (OAuth 2.0 / OIDC) y cuenta con **SMTP real** (ej. Gmail con Contraseña de Aplicación).

### 3.2 Variables sensibles gestionadas mediante User Secrets

Las credenciales y claves sensibles no se almacenan en `appsettings.json` ni en el repositorio; cada proyecto las lee localmente desde **ASP.NET Core User Secrets** (o variables de entorno):

| Proyecto | Claves configuradas en User Secrets | Propósito |
|---|---|---|
| **Auth.Api** | `Jwt:SecretKey`, `InternalServices:ApiKey`, `GoogleAuth:ClientId`, `GoogleAuth:ClientSecret`, `SeedAdmin:Email`, `SeedAdmin:Password` | Firma de JWT, comunicación interna, autenticación Google OIDC y seeding del administrador inicial. |
| **Usuarios.Api** | `Jwt:SecretKey`, `InternalServices:ApiKey` | Validación de JWT emitidos por `Auth.Api` y protección de endpoints internos. |
| **Notificaciones.Api** | `Jwt:SecretKey`, `InternalServices:ApiKey`, `Smtp:Host`, `Smtp:Port`, `Smtp:UseStartTls`, `Smtp:Username`, `Smtp:Password`, `Smtp:FromEmail` | Validación de JWT administrativo, protección interna y envío SMTP real con `MailKit`. |

Las claves compartidas (`Jwt:SecretKey` e `InternalServices:ApiKey`) deben coincidir en los tres microservicios y se registran localmente mediante `dotnet user-secrets --project <Proyecto> set "<Clave>" "<Valor>"`.

### 3.3 Configuración de Google Cloud (OpenID Connect) — Sin publicar secretos
1. Ingresa a [Google Cloud Console](https://console.cloud.google.com/) y crea un proyecto de prueba (ej. `AA01-Seguridad-Distribuida`).
2. En **Google Auth Platform → Público (Audience)**:
   - Tipo de usuario: **Externos** (modo prueba).
   - Agrega tu correo personal en **Usuarios de prueba (Test users)**.
   - Scopes solicitados: `openid`, `email`, `profile`.
3. En **Google Auth Platform → Clientes (Clients) → Crear cliente de OAuth**:
   - Tipo de aplicación: **Aplicación web**.
   - **Orígenes de JavaScript autorizados:** `https://localhost:7001`
   - **URI de redirección autorizados:** `https://localhost:7001/api/auth/google/callback`
4. Guarda el `Client ID` y `Client Secret` únicamente en **User Secrets** de `Auth.Api`.

### 3.4 Configuración de correo real con Gmail (SMTP + MailKit)
1. Activa la **Verificación en 2 pasos** en tu cuenta de Google.
2. En **Seguridad → Contraseñas de aplicaciones** (`https://myaccount.google.com/apppasswords`), genera una clave de 16 caracteres para `Notificaciones.Api`.
3. Guárdala únicamente en `Smtp:Password` mediante `dotnet user-secrets`.

---

## 4. Migraciones de Base de Datos y Scripts SQL

Las tres bases de datos independientes (`AuthDB`, `UsuariosDB`, `NotificacionesDB`) se crean aplicando las migraciones de EF Core o ejecutando los scripts SQL idempotentes en `docs/sql/`:

```powershell
# Opción A: Restaurar herramienta local dotnet-ef y aplicar migraciones
dotnet tool restore
dotnet ef database update --project Auth.Api
dotnet ef database update --project Usuarios.Api
dotnet ef database update --project Notificaciones.Api

# Opción B: Ejecutar scripts SQL idempotentes incluidos en docs/sql/
# 1. Crear bases AuthDB, UsuariosDB y NotificacionesDB en SQL Server
# 2. Ejecutar docs/sql/AuthDB.sql, docs/sql/UsuariosDB.sql y docs/sql/NotificacionesDB.sql
```

### Datos ficticios de prueba
- **Administrador inicial (Seeding seguro):** configurado mediante `SeedAdmin:Email` / `SeedAdmin:Password` en User Secrets (`admin@comercial-ecuador.test`).
- **Clientes ficticios en colección Postman:**
  - `carlos.mendoza@ejemplo.test` (Quito, rol `Cliente`)
  - `lucia.torres@ejemplo.test` (Guayaquil, rol `Cliente`)
- **Correo real de pruebas:** buzón real configurado localmente en la variable de entorno de Postman `correo_real_pruebas` para evidenciar la entrega real de correos.

---

## 5. Ejecución de los Tres Microservicios

Confía el certificado HTTPS de desarrollo (una sola vez):
```powershell
dotnet dev-certs https --trust
```

Luego inicia las tres APIs por separado (usando el script auxiliar o en tres terminales / *Multiple Startup Projects* en Visual Studio):

```powershell
# Inicio rápido de los 3 microservicios en ventanas independientes:
.\scripts\iniciar-apis.ps1

# O de forma manual en 3 terminales:
dotnet run --project Notificaciones.Api --launch-profile https   # https://localhost:7003
dotnet run --project Usuarios.Api --launch-profile https         # https://localhost:7002
dotnet run --project Auth.Api --launch-profile https             # https://localhost:7001
```

- **Portal mínimo (Google OIDC + 2FA):** `https://localhost:7001/index.html`
- **Restablecimiento de contraseña:** `https://localhost:7001/reset-password.html`
- **Swagger:** `/swagger` en los puertos `7001`, `7002` y `7003`.

---

## 6. Diferenciación Técnica: Timeout de `HttpClient` vs HTTP 504 Gateway Timeout

En el **Caso de Prueba 14**, `Auth.Api` configura un `Timeout` explícito de **5 segundos** para `UsuariosApi` en `Program.cs`. Al enviar la cabecera de prueba en entorno `Development` `X-Simulate-Delay-Ms: 8000` hacia `POST /api/auth/register`:
1. `HttpClient` cancela la solicitud en el cliente al superar los 5 segundos y lanza `TaskCanceledException` (subclase de `OperationCanceledException`) con `cancellationToken.IsCancellationRequested == false`.
2. `UsuariosApiClient` captura específicamente `catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)` y lo clasifica como `DownstreamErrorKind.HttpClientTimeout`.
3. `Auth.Api` ejecuta la compensación (elimina el usuario pendiente en `AuthDB`) y responde **`503 Service Unavailable`** con `errorCode: "HTTP_CLIENT_TIMEOUT"`.
4. **¿Por qué NO se retorna HTTP 504?** Porque `504 Gateway Timeout` corresponde a un **proxy inverso o API Gateway** (RFC 9110) que no recibió respuesta a tiempo de un servidor *upstream*. Al no existir API Gateway/YARP en este primer bimestre, fabricar un `502`/`504` sería semánticamente incorrecto; devolver `503` con código de diagnóstico explícito refleja con precisión que una dependencia interna excedió el tiempo límite sin filtrar información interna.

---

## 7. Matriz de Casos de Prueba (Colección Postman)

Importa `docs/postman/AA01_SeguridadDistribuida.postman_collection.json` y `docs/postman/AA01_Local.postman_environment.json` en Postman. Antes de ejecutar, asigna localmente tus valores en `admin_password` y `correo_real_pruebas`, y desactiva la verificación SSL en Postman para `localhost`.

| N.º | Caso de Prueba | Petición en Postman | Resultado Verificado |
|---|---|---|---|
| 00 | Login Administrador inicial | `00 - Login Administrador Inicial` | `200 OK`, guarda `admin_jwt` y `admin_id`. |
| 1 | Registrar Cliente válido | `Caso 01 - Registrar Cliente válido` | `201 Created`, identidad en `AuthDB` (`Cliente`), perfil en `UsuariosDB` y bienvenida vía `Notificaciones.Api`. |
| 2 | Correo duplicado | `Caso 02 - Registro con correo duplicado` | `409 Conflict`, sin duplicados. |
| 3 | Login local correcto, erróneo y bloqueo | `Caso 03a` y `Caso 03b` | `200 OK` con JWT; `401` genérico ante error; `423 Locked` al 5.º intento fallido. |
| 4 | Perfil propio válido / sin token o vencido | `Caso 04a` y `Caso 04b` | `200 OK` con JWT válido; `401 Unauthorized` con JWT vencido/inválido (`ClockSkew = 0`). |
| 5 | Cliente consulta ruta administrativa | `Caso 05 - Cliente intenta ruta administrativa` | `403 Forbidden`. |
| 6 | Admin modifica estado/rol de cuenta | `Caso 06 - Administrador modifica estado de cuenta` | `200 OK` persistido y aplicado al acceso posterior (con protección `409` del último admin activo). |
| 7 | Inicio de sesión real con Google | `Caso 07` + navegador en `https://localhost:7001/index.html` | Validación en servidor del ID token, vinculación por `sub`, rol `Cliente` y JWT propio emitido. |
| 8 | Rechazar token Google inválido | `Caso 08 - Rechazar token Google inválido` | `401 Unauthorized`, sin crear sesión ni emitir JWT. |
| 9 | Recuperación por correo real | `Caso 09 - Solicitar recuperación por correo real` | `200 OK` genérico + correo real recibido en buzón con enlace funcional. |
| 10 | Restablecer con token válido | `Caso 10 - Restablecer contraseña con token válido` | `200 OK`, hash PBKDF2 actualizado y login exitoso con la nueva clave. |
| 11 | Token vencido, alterado o reutilizado | `Caso 11 - Rechazar token vencido, alterado o reutilizado` | `400 Bad Request` rechazado (rotación de `SecurityStamp`). |
| 12 | Detener `Usuarios.Api` y registrar cuenta | `Caso 12 - Detener Usuarios.Api y registrar cuenta` | `503 Service Unavailable` + `compensacionEjecutada: true`. |
| 13 | Detener `Notificaciones.Api` y recuperar | `Caso 13 - Detener Notificaciones.Api y recuperar cuenta` | `503 Service Unavailable` controlado sin divulgar token ni enlace. |
| 14 | Latencia superior al Timeout | `Caso 14 - Simular latencia superior al Timeout` | `TaskCanceledException` manejada → `503` con `HTTP_CLIENT_TIMEOUT`. |
| 15 | Consumir `Notificaciones.Api` sin autorización | `Caso 15 - Consumir Notificaciones.Api sin autorización` | `401 Unauthorized`. |
| 16 | Cambiar contraseña con actual incorrecta | `Caso 16 - Cambiar contraseña con actual incorrecta` | `400 Bad Request`, hash sin cambios. |
| Opc. | 2FA TOTP (Google/Microsoft Authenticator) | Carpeta `Opcional - 2FA (TOTP)` (`2FA-1`, `2FA-2`, `2FA-3`) | Activación TOTP, verificación en login y 10 códigos de recuperación de un solo uso. |
