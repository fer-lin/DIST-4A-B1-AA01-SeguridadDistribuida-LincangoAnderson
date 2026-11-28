# Sistema Distribuido de Autenticación y Seguridad (AA01)

**Institución:** Instituto Superior Tecnológico Cordillera — Carrera de Desarrollo de Software  
**Asignatura:** Aplicaciones Distribuidas — Paralelo 4A  
**Actividad:** AA01 - Actividad Autónoma (Módulo distribuido de identidad, seguridad y gestión de usuarios para el Sistema Distribuido de Gestión Comercial)  
**Stack:** ASP.NET Core Web API (.NET 10 LTS), SQL Server LocalDB, Entity Framework Core, ASP.NET Core Identity (PBKDF2), JWT Bearer, Google OpenID Connect, MailKit SMTP, `IHttpClientFactory` y 2FA TOTP (opcional).

---

## 1. Arquitectura Distribuida y Separación de Bases de Datos

Cada microservicio se ejecuta como un proceso independiente, posee sus propios controladores, su propio `DbContext` y su propia base de datos en SQL Server. **No existen claves foráneas entre bases de datos ni `DbContext` compartidos**; la correlación se realiza únicamente mediante el identificador compartido `UsuarioId`.

```mermaid
flowchart LR
    Browser["Navegador / Postman\n(Interfaz mínima HTML)"]
    Google["Google Identity\n(OpenID Connect)"]
    SMTP["Servidor SMTP Real\n(Gmail / Brevo)"]

    subgraph Microservicios["Microservicios ASP.NET Core Web API (.NET 10)"]
        Auth["Auth.Api\nhttps://localhost:7001"]
        Users["Usuarios.Api\nhttps://localhost:7002"]
        Notif["Notificaciones.Api\nhttps://localhost:7003"]
    end

    AuthDB[("AuthDB\nASP.NET Identity\nUsuarios, Roles, Logins")]
    UsersDB[("UsuariosDB\nPerfiles\nHistorialCambiosPerfil")]
    NotifDB[("NotificacionesDB\nEnviosCorreo\nPlantillas")]

    Browser -->|"HTTPS / JSON + OIDC"| Auth
    Browser -->|"HTTPS + Bearer JWT"| Users
    Browser -->|"HTTPS + Bearer JWT (Admin)"| Notif

    Auth <-->|"OAuth 2.0 / OIDC\n(code + id_token JWKS)"| Google
    Auth -->|"IHttpClientFactory\nX-Internal-Api-Key"| Users
    Auth -->|"IHttpClientFactory\nX-Internal-Api-Key"| Notif
    Users -->|"IHttpClientFactory\nX-Internal-Api-Key"| Notif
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

> **IMPORTANTE:** Ningún secreto (clave JWT, `ClientSecret` de Google, contraseña SMTP, clave interna entre APIs ni contraseña del administrador semilla) está guardado en el repositorio. Todo se configura localmente con **User Secrets** (o variables de entorno).

### 3.1 Requisitos instalados
- **.NET 10 SDK** (o compatible con `net10.0`)
- **SQL Server LocalDB** (`(localdb)\MSSQLLocalDB`)
- **Postman** (para importar la colección y entorno en `docs/postman/`)
- Una cuenta de **Google Cloud** (proyecto de prueba OAuth) y una cuenta de correo con **SMTP real** (ej. Gmail con Contraseña de Aplicación o Brevo SMTP).

### 3.2 Configurar User Secrets en los 3 proyectos

Ejecuta estos comandos desde la raíz del repositorio reemplazando los valores de ejemplo por tus propios secretos locales (asegúrate de usar el **mismo** `Jwt:SecretKey` e `InternalServices:ApiKey` en los tres proyectos):

```powershell
# 1. Auth.Api
dotnet user-secrets --project Auth.Api set "Jwt:SecretKey" "CAMBIAR_POR_CLAVE_SECRETA_MINIMO_32_CARACTERES_12345!"
dotnet user-secrets --project Auth.Api set "InternalServices:ApiKey" "CAMBIAR_POR_CLAVE_INTERNA_COMPARTIDA_AA01"
dotnet user-secrets --project Auth.Api set "GoogleAuth:ClientId" "TU_GOOGLE_CLIENT_ID.apps.googleusercontent.com"
dotnet user-secrets --project Auth.Api set "GoogleAuth:ClientSecret" "TU_GOOGLE_CLIENT_SECRET"
dotnet user-secrets --project Auth.Api set "SeedAdmin:Email" "admin@comercial-ecuador.test"
dotnet user-secrets --project Auth.Api set "SeedAdmin:Password" "AdminSeguro#2026!"

# 2. Usuarios.Api
dotnet user-secrets --project Usuarios.Api set "Jwt:SecretKey" "CAMBIAR_POR_CLAVE_SECRETA_MINIMO_32_CARACTERES_12345!"
dotnet user-secrets --project Usuarios.Api set "InternalServices:ApiKey" "CAMBIAR_POR_CLAVE_INTERNA_COMPARTIDA_AA01"

# 3. Notificaciones.Api
dotnet user-secrets --project Notificaciones.Api set "Jwt:SecretKey" "CAMBIAR_POR_CLAVE_SECRETA_MINIMO_32_CARACTERES_12345!"
dotnet user-secrets --project Notificaciones.Api set "InternalServices:ApiKey" "CAMBIAR_POR_CLAVE_INTERNA_COMPARTIDA_AA01"
dotnet user-secrets --project Notificaciones.Api set "Smtp:Host" "smtp.gmail.com"
dotnet user-secrets --project Notificaciones.Api set "Smtp:Port" "587"
dotnet user-secrets --project Notificaciones.Api set "Smtp:UseStartTls" "true"
dotnet user-secrets --project Notificaciones.Api set "Smtp:Username" "tu.correo@gmail.com"
dotnet user-secrets --project Notificaciones.Api set "Smtp:Password" "TU_CONTRASENA_DE_APLICACION_GMAIL_16_LETRAS"
dotnet user-secrets --project Notificaciones.Api set "Smtp:FromEmail" "tu.correo@gmail.com"
```

### 3.3 Configuración de Google Cloud (OpenID Connect) — Sin publicar secretos
1. Ingresa a [Google Cloud Console](https://console.cloud.google.com/) y crea un proyecto de prueba (ej. `AA01-Seguridad-Distribuida`).
2. Ve a **APIs y servicios → Pantalla de consentimiento de OAuth** (o **Google Auth Platform → Branding / Audience**):
   - Tipo de usuario: **Externo** (modo Pruebas).
   - Agrega tu correo personal en **Usuarios de prueba (Test users)**.
   - Scopes solicitados: `openid`, `email`, `profile`.
3. Ve a **Credenciales → Crear credenciales → ID de cliente de OAuth**:
   - Tipo de aplicación: **Aplicación web**.
   - Orígenes de JavaScript autorizados: `https://localhost:7001`
   - **URI de redirección autorizado:** `https://localhost:7001/api/auth/google/callback`
4. Copia `Client ID` y `Client Secret` y guárdalos únicamente en **User Secrets** de `Auth.Api` (paso 3.2).

### 3.4 Configuración de correo real con Gmail (SMTP + MailKit)
1. Activa la **Verificación en 2 pasos** en tu cuenta de Google.
2. En **Seguridad → Contraseñas de aplicaciones**, genera una contraseña de 16 caracteres para `Notificaciones.Api`.
3. Guárdala únicamente en `Smtp:Password` mediante `dotnet user-secrets` (paso 3.2).

---

## 4. Migraciones de Base de Datos y Scripts SQL

Las tres bases de datos independientes (`AuthDB`, `UsuariosDB`, `NotificacionesDB`) pueden crearse aplicando las migraciones de EF Core o ejecutando los scripts SQL idempotentes ubicados en `docs/sql/`:

```powershell
# Opción A: Aplicar migraciones con EF Core
dotnet ef database update --project Auth.Api
dotnet ef database update --project Usuarios.Api
dotnet ef database update --project Notificaciones.Api

# Opción B: Usar los scripts SQL generados en docs/sql/
# 1. Crear bases AuthDB, UsuariosDB y NotificacionesDB en SQL Server
# 2. Ejecutar docs/sql/AuthDB.sql, docs/sql/UsuariosDB.sql y docs/sql/NotificacionesDB.sql
```

### Datos ficticios de prueba
- **Administrador inicial (Seeding seguro):** configurado vía `SeedAdmin:Email` / `SeedAdmin:Password` en User Secrets (ejemplo: `admin@comercial-ecuador.test`).
- **Clientes ficticios en colección Postman:**
  - `carlos.mendoza@ejemplo.test` (Quito, rol `Cliente`)
  - `lucia.torres@ejemplo.test` (Guayaquil, rol `Cliente`)
- **Correo real de pruebas:** tu buzón real configurado en la variable de entorno de Postman `correo_real_pruebas` para evidenciar el correo de bienvenida y el enlace real de recuperación.

---

## 5. Ejecución de los Tres Microservicios

Abre **tres terminales separadas** (o configura *Multiple Startup Projects* en Visual Studio) y ejecuta cada API de forma independiente:

```powershell
# Terminal 1 - Notificaciones.Api (https://localhost:7003)
dotnet run --project Notificaciones.Api --launch-profile https

# Terminal 2 - Usuarios.Api (https://localhost:7002)
dotnet run --project Usuarios.Api --launch-profile https

# Terminal 3 - Auth.Api (https://localhost:7001)
dotnet run --project Auth.Api --launch-profile https
```

- **Portal mínimo (Google OIDC + 2FA):** `https://localhost:7001/index.html`
- **Restablecimiento de contraseña:** `https://localhost:7001/reset-password.html`
- **Swagger:** `/swagger` en cada uno de los tres puertos (`7001`, `7002`, `7003`).

---

## 6. Diferenciación Técnica: Timeout de `HttpClient` vs HTTP 504 Gateway Timeout

En el **Caso de Prueba 14**, `Auth.Api` configura un `Timeout` explícito de **5 segundos** para `UsuariosApi` en `Program.cs`. Al enviar la cabecera de prueba en entorno `Development` `X-Simulate-Delay-Ms: 8000` hacia `POST /api/auth/register`:
1. `HttpClient` cancela la solicitud en el cliente al superar los 5 segundos y lanza `TaskCanceledException` (subclase de `OperationCanceledException`) con `cancellationToken.IsCancellationRequested == false`.
2. `UsuariosApiClient` captura específicamente `catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)` y lo clasifica como `DownstreamErrorKind.HttpClientTimeout`.
3. `Auth.Api` ejecuta la compensación (borra el usuario incompleto en `AuthDB`) y responde **`503 Service Unavailable`** con `errorCode: "HTTP_CLIENT_TIMEOUT"`.
4. **¿Por qué NO se retorna HTTP 504?** Porque `504 Gateway Timeout` corresponde a un **proxy inverso o API Gateway** (RFC 9110) que no recibió respuesta a tiempo de un servidor *upstream*. Dado que en este bimestre no existe API Gateway/YARP, fabricar un `504` o `502` sería semánticamente incorrecto; devolver `503` con código de diagnóstico explícito refleja con precisión que una dependencia interna no estuvo disponible dentro del tiempo límite sin filtrar detalles internos.

---

## 7. Matriz de Casos de Prueba (Colección Postman)

Importa `docs/postman/AA01_SeguridadDistribuida.postman_collection.json` y `docs/postman/AA01_Local.postman_environment.json` en Postman.

| N.º | Caso de Prueba | Endpoint / Acción | Resultado Verificado |
|---|---|---|---|
| 1 | Registrar Cliente válido | `POST /api/auth/register` | `201 Created`, usuario en `AuthDB` (rol `Cliente`), perfil en `UsuariosDB`, correo real en `NotificacionesDB`. |
| 2 | Correo duplicado o datos inválidos | `POST /api/auth/register` | `409 Conflict` / `400 Bad Request`, sin duplicados. |
| 3 | Login local correcto, erróneo y bloqueo | `POST /api/auth/login` | `200 OK` con JWT; `401` genérico ante error; `423 Locked` al 5.º intento fallido. |
| 4 | Perfil sin token o con JWT vencido | `GET /api/perfiles/mio` | `401 Unauthorized` (ClockSkew = 0). |
| 5 | Cliente consulta perfil ajeno o ruta admin | `GET /api/perfiles/{otroId}` y `GET /api/admin/usuarios` | `403 Forbidden`. |
| 6 | Admin modifica rol/estado y protege último admin | `PUT /api/admin/usuarios/{id}/estado` y `/rol` | `200 OK` aplicado en login posterior; `409 Conflict` al intentar deshabilitar último admin activo. |
| 7 | Inicio de sesión real con Google | Navegador → `https://localhost:7001/index.html` → botón Google | Validación de ID token en servidor, alta por `sub` con rol `Cliente` y JWT propio emitido. |
| 8 | Rechazar respuesta/token Google inválido | `POST /api/auth/google/token` y `GET /api/auth/google/callback` | `401 Unauthorized`, sin crear sesión ni emitir JWT. |
| 9 | Recuperación por correo real | `POST /api/auth/forgot-password` | `200 OK` genérico + correo real recibido con enlace funcional. |
| 10 | Restablecer con token válido | `POST /api/auth/reset-password` (o `reset-password.html`) | `200 OK`, hash PBKDF2 actualizado y login exitoso con nueva clave. |
| 11 | Token vencido, alterado o reutilizado | `POST /api/auth/reset-password` | `400 Bad Request` rechazado (rotación de `SecurityStamp`). |
| 12 | Detener `Usuarios.Api` y registrar cuenta | Detener puerto `7002` + `POST /api/auth/register` | `503 Service Unavailable` + compensación en `AuthDB`. |
| 13 | Detener `Notificaciones.Api` y recuperar | Detener puerto `7003` + `POST /api/auth/forgot-password` | `503 Service Unavailable` controlado sin exponer token ni enlace. |
| 14 | Latencia superior al Timeout | `POST /api/auth/register` con `X-Simulate-Delay-Ms: 8000` | `TaskCanceledException` manejada → `503` con `HTTP_CLIENT_TIMEOUT`. |
| 15 | Consumir `Notificaciones.Api` sin autorización | `POST /api/internal/notificaciones/bienvenida` sin `X-Internal-Api-Key` | `401 Unauthorized`. |
| 16 | Cambiar contraseña con actual incorrecta | `POST /api/auth/change-password` | `400 Bad Request`, hash sin cambios. |
| Opc. | 2FA TOTP (Google/Microsoft Authenticator) | `/api/auth/2fa/setup`, `/enable`, `/login-2fa`, `/disable` | Activación TOTP, verificación en login y 10 códigos de recuperación de un solo uso. |
