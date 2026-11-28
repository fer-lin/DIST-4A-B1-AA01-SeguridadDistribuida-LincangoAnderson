# Sistema Distribuido de Autenticación y Seguridad (AA01)
**Institución:** Instituto Superior Tecnológico Cordillera — Carrera de Desarrollo de Software  
**Asignatura:** Aplicaciones Distribuidas — Paralelo 4A  
**Estudiante:** Anderson Lincango  
**Actividad:** AA01 - Actividad Autónoma (Módulo distribuido de identidad, seguridad y gestión de usuarios para el Sistema Distribuido de Gestión Comercial)  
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
