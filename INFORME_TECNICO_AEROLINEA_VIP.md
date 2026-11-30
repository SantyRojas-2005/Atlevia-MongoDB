<div class="cover-page">

# UNIVERSIDAD / FACULTAD · PRIMERA ENTREGA — SEGUNDO PARCIAL

## Proyecto: Sistema Web Monolítico Aerolínea VIP (**ALTÉVIA**)

- **Asignatura:** Desarrollo Web (ASP.NET Core MVC)
- **Grupo:** Grupo 03
- **Integrantes (completar nombres completos antes de entrega):**
  - `[Integrante 1 — Nombre completo]`
  - `[Integrante 2 — Nombre completo]`
  - `[Integrante 3 — Nombre completo]`
  - `[Integrante 4 — Nombre completo]`
- **Fecha de entrega:** 30 de noviembre de 2026 (versión actualizada)
- **Stack tecnológico:** ASP.NET Core 9.0 MVC (`net9.0`), Entity Framework Core (SQL Server `AerolineaCore_Identity`), MongoDB (`AerolineaVIP_MongoBD`, `MongoDB.Driver 3.14.1`), ASP.NET Core Identity, login federado Microsoft + Google, Bootstrap 5

</div>

---

# INFORME TÉCNICO – PROYECTO AEROLÍNEA VIP (ALTÉVIA)

**Proyecto:** Sistema Web Monolítico para Compra, Reserva y Administración de Pasajes de Aerolínea VIP (`MoldeMVC_Core`)  
**Framework y Plataforma:** ASP.NET Core 9.0 MVC (`net9.0`), Entity Framework Core (SQL Server), MongoDB.Driver `3.14.1`, ASP.NET Core Identity, Microsoft.AspNetCore.Authentication.MicrosoftAccount `9.0.23`, Microsoft.AspNetCore.Authentication.Google `9.0.*`, Bootstrap 5, jQuery  
**Fecha del informe:** 30 de noviembre de 2026 (actualiza la versión del 28 de noviembre de 2026)  

---

## 1. Resumen Ejecutivo

El sistema **Aerolínea VIP (identidad visual ALTÉVIA)** fue desarrollado como aplicación web monolítica en ASP.NET Core 9.0 MVC bajo arquitectura de **persistencia políglota** (SQL Server para identidad y RBAC; MongoDB para las 11 colecciones operacionales de vuelos, itinerarios, aeronaves, aeropuertos, rutas, catálogos, reservas, pasajeros, compras, pagos simulados, check-in y comprobantes).

Durante el desarrollo y cierre técnico se cumplieron todas las directrices arquitectónicas definidas:
- Eliminación integral del patrón *ViewModel*: todas las vistas Razor y controladores operan directamente sobre las clases de entidad y sus respectivas clases parciales (`<Entidad>.cs` + `<Entidad>_PARTIAL.cs`).
- Eliminación de `ViewData`, `ViewBag` y `TempData` en todos los controladores de aplicación, vistas Razor y páginas personalizadas de Identity.
- Ausencia total de capas clásicas de persistencia (`Persistence/` / `Repositories/`) y carpetas separadas de validaciones (`Validaciones/`).
- Ejecución 100 % asíncrona (`async`/`await`) en controladores, consultas de base de datos e inicialización de roles.
- Inicio de sesión federado con **dos proveedores externos: Microsoft y Google** (OAuth 2.0), ambos integrados con ASP.NET Core Identity y con asignación automática del rol `Cliente` a las cuentas nuevas (ver sección 6).
- Correcciones posteriores a la revisión técnica del 30 de noviembre: bloqueo de cancelaciones sobre vuelos ya realizados o con check-in completado, control de concurrencia al confirmar asientos, almacenamiento de nombres y apellidos del usuario y textos de pantalla neutrales respecto al proveedor externo (ver sección 12).
- Compilación limpia (`0 Advertencia(s)`, `0 Errores`) y, en la versión del 28 de noviembre, validación funcional en vivo frente a SQL Server y MongoDB locales en **45 verificaciones HTTP E2E consecutivas aprobadas**, cubriendo CRUD completo de entidades administrables, generación dinámica de vuelos futuros en el script de datos y todas las políticas de Decisiones Pendientes (`DP-01` a `DP-15`).

---

## 2. Arquitectura del Sistema y Patrón con Clases Parciales

El proyecto sigue la convención de organización modular directa entre Controladores, Modelos parciales y Vistas Razor, inspirada en el proyecto guía `02_AerolineaVIP_CRUD\01_AerolineaVIP_Mongo_NetCore`:

```mermaid
flowchart LR
    U["Navegador Cliente / Staff / Admin"] --> MW["Pipeline ASP.NET Core\n(Session -> Auth -> Authz)"]
    MW --> C["Controladores MVC + Parciales\n(14 controladores en 22 archivos, 100% async)"]
    MW --> ID["ASP.NET Core Identity\n(Login, Register, ExternalLogin Microsoft / Google)"]
    C --> M["Entidades de Dominio + _PARTIAL.cs\n(Metadatos BSON, Validaciones, UI)"]
    C --> MC["AerolineaMongoContext (Singleton)\n11 colecciones MongoDB"]
    ID --> EF["ApplicationDbContext (EF Core)\nSQL Server AerolineaCore_Identity"]
    C --> EF
```

### Decisiones estructurales implementadas
1. **Modelos con clases parciales (`Entidad.cs` + `Entidad_PARTIAL.cs`):**
   - Cada colección MongoDB posee su clase principal con atributos `[BsonId]`, `[BsonRepresentation]` y `[BsonIgnoreExtraElements]`, acompañada de su archivo `<Entidad>_PARTIAL.cs` con `[ModelMetadataType]`, atributos `DataAnnotations`, validación personalizada (`CedulaEcuatorianaAttribute`), propiedades `[BsonIgnore, ValidateNever]` auxiliares para formularios/listados/filtros y métodos de cálculo del dominio.
   - Se eliminaron todos los archivos y clases `*ViewModel`. Los modelos adicionales son `ErrorAplicacion.cs` (página de error), `MongoDbSettings.cs` (configuración), `UsuarioSistema.cs` / `UsuarioSistema_PARTIAL.cs` (administración de usuarios y roles de Identity) y `ComprobantePdfBuilder.cs` (generación del PDF académico).
   - Algunas clases parciales declaran clases auxiliares de apoyo que no se guardan en MongoDB (por ejemplo `AsientoVuelo`, `OpcionItinerario`, `DestinoResumen`, `HorarioOperacion` y `ComprobanteResumen`, junto a `RolSistema` y `ReservaEnCursoSession`). No son ViewModels: viven en `Models/` junto a su entidad y solo agrupan datos calculados que la entidad expone a la vista. Las vistas parciales `_TarjetaVuelo.cshtml` y `_MapaAsientos.cshtml` reciben un `Tuple<...>` como modelo.
   - Las páginas de Identity (`Login`, `Register`, `ExternalLogin`) conservan el `InputModel` anidado propio del scaffolding estándar de Razor Pages.
2. **Controladores parciales directos al contexto MongoDB:**
   - Se omitió la carpeta `Persistence/` y se inyectó directamente `AerolineaMongoContext` (registrado como `Singleton`) junto a `UserManager<IdentityUser>` y `RoleManager<IdentityRole>` en los controladores.
   - Los controladores extensos se dividieron en clases parciales por responsabilidad:
     - `AdminController.cs`, `AdminController_Vuelos.cs`, `AdminController_Aeronaves.cs` (redirección al CRUD de aeronaves), `AdminController_Reportes.cs`
     - Controladores CRUD independientes: `AeronavesController.cs`, `AeropuertosController.cs`, `RutasController.cs`, `CatalogosController.cs`, `ItinerariosController.cs`
     - `ReservasController.cs`, `ReservasController_Flujo.cs`, `ReservasController_Validaciones.cs`
     - `ComprasController.cs`, `ComprasController_Validaciones.cs`
     - `GestionUsuariosPermisosController.cs`, `GestionUsuariosPermisosController_Roles.cs`
     - `VuelosController.cs`, `VuelosController_Validaciones.cs`
     - `HomeController.cs`, `CounterController.cs`, `CheckInController.cs`, `ComprobantesController.cs`
3. **Cero carpeta `Validaciones/`:** Todas las reglas de validación de formato, cédula ecuatoriana (Módulo 10), fechas de operación, cruces de aeronave y tarjetas simuladas residen dentro de `<Entidad>_PARTIAL.cs` y `<Controller>_Validaciones.cs`.

---

## 3. Persistencia Políglota: SQL Server + MongoDB (11 Colecciones)

La persistencia separa estrictamente seguridad/identidad y operación aeronáutica:

| Motor | Instancia / Cadena | Base de datos | Responsabilidad |
| :--- | :--- | :--- | :--- |
| **SQL Server** | `Server=.;Database=AerolineaCore_Identity;User Id=sa;Password=123;MultipleActiveResultSets=true;TrustServerCertificate=True` | `AerolineaCore_Identity` | Tablas estándar de ASP.NET Core Identity (`AspNetUsers`, `AspNetRoles`, `AspNetRoleClaims`, `AspNetUserRoles`, `AspNetUserLogins`, `AspNetUserClaims`, `AspNetUserTokens`, `__EFMigrationsHistory`). |
| **MongoDB** | `mongodb://localhost:27017` | `AerolineaVIP_MongoBD` | Las 11 colecciones operacionales oficiales sin duplicar usuarios ni roles de seguridad. |

### Colecciones MongoDB configuradas en `AerolineaMongoContext`
Se utilizan exactamente las 11 colecciones especificadas en `01_Estructura_AerolineaVIP_Mongo.js`:
1. `catalogos` (tipos de documento, métodos de pago, marcas de tarjeta, estados de vuelo/reserva/aeronave/comprobante)
2. `aeropuertos` (UIO, GYE, MEC, GPS, etc.)
3. `rutas` (con frecuencias embebidas y tarifas referenciales)
4. `aeronaves` (flota Embraer Phenom 300E y matriz de 7 asientos)
5. `vuelos` (con snapshot embebido de ruta, frecuencia y aeronave anulable)
6. `pasajeros`
7. `itinerarios` (tramos de conexión con escala en GYE)
8. `reservas` (referencia lógica por `usuarioId` hacia `AspNetUsers.Id` de SQL Server)
9. `asignaciones` (asientos 1–7, `importeTramo`, estado e información embebida `checkIn`)
10. `compras` (subdocumentos `pagos` simulados y `comprobantes`)
11. `datosEmisor` (razón comercial, identificación y leyenda académica de comprobantes)

En los campos monetarios `decimal` se mantuvo `[BsonRepresentation(BsonType.Double)]` para satisfacer la validación `$jsonSchema` (`bsonType: "double"`) de MongoDB, y los campos anulables previstos por el esquema (`vuelos.aeronave`, `asignaciones.checkIn`, `reservas.fechaExpiracion`) se serializan explícitamente cuando corresponden sin omisiones incompatibles.

---

## 4. Estructura del Proyecto y Carpeta `database/`

Los scripts de base de datos (`database/`) y el informe técnico (`INFORME_TECNICO_AEROLINEA_VIP.md`) se mantienen en `Proyecto Aerolinea\`, separados fuera de la solución `MoldeMVC_Core\`:

```text
Proyecto Aerolinea/
├── .gitignore                                (exclusión de bin/, obj/, .vs/, packages/, *.zip)
├── database/
│   ├── 01_Estructura_AerolineaVIP_Mongo.js   (creación idempotente de 11 colecciones + índices)
│   ├── 02_Datos_AerolineaVIP_Mongo.js        (datos semilla + generación dinámica de 14 días futuros)
│   ├── 03_Vuelos_Proximos_AerolineaVIP_Mongo.js (agrega vuelos e itinerarios faltantes de los próximos 30 días, sin borrar)
│   └── AerolineaCore_Identity.sql            (base SQL Server AerolineaCore_Identity)
├── README.md                                 (guía rápida de instalación y ejecución)
├── INFORME_TECNICO_AEROLINEA_VIP.md
├── INFORME_TECNICO_AEROLINEA_VIP.pdf
└── MoldeMVC_Core/
    ├── MoldeMVC_Core.slnx
    └── MoldeMVC_Core/
        ├── Areas/Identity/Pages/...
        ├── Controllers/                      (22 archivos .cs: 14 controladores con sus clases parciales)
        ├── Data/
        │   ├── AerolineaMongoContext.cs
        │   ├── ApplicationDbContext.cs
        │   ├── DebeAceptarAttribute.cs           (validación de casillas obligatorias)
        │   ├── MensajesEnEspanol.cs              (mensajes de validación e Identity en español)
        │   ├── NombreUsuario.cs                  (nombres y apellidos como claims de Identity)
        │   └── Migrations/
        ├── Models/                           (11 Entidad.cs + 11 Entidad_PARTIAL.cs + ErrorAplicacion + MongoDbSettings + UsuarioSistema + UsuarioSistema_PARTIAL + ComprobantePdfBuilder)
        ├── Roles/                            (RolesUsuarios.cs, PermisosExtensions.cs)
        ├── Views/                            (Vistas Razor por módulo: Admin, Aeronaves, Aeropuertos, Rutas, Catalogos, Itinerarios, Vuelos, Reservas, Compras, Comprobantes, CheckIn, Counter, GestionUsuariosPermisos, Home, Shared)
        ├── wwwroot/                          (CSS ALTÉVIA, JS, logo.svg, SVGs tarjetas)
        ├── Program.cs
        └── appsettings.json
```

- `AerolineaCore_Identity.sql` reproduce de forma idempotente la base `AerolineaCore_Identity` en SQL Server, sus tablas de Identity, claves foráneas, índices y registro inicial de `__EFMigrationsHistory` (`00000000000000_CreateIdentitySchema`).
- `02_Datos_AerolineaVIP_Mongo.js`, además de cargar los 44 vuelos e historial inicial de referencia, ejecuta un bloque dinámico (`generarProgramacionFutura`) calculado desde la fecha actual (`new Date()`) que siembra **44 vuelos futuros y 14 itinerarios activos para los próximos 14 días** (`AV-01` en `UIO ↔ MEC`, `AV-02` en `UIO ↔ GYE` y `AV-03` en el circuito dominical `UIO ↔ GYE ↔ GPS` cumpliendo `DP-03` y `DP-10`). Adicionalmente, un usuario `Administrador` o `SuperUsuario` puede ampliar el calendario desde `/Admin/Vuelos` con **Generar vuelos desde frecuencias**.
- `03_Vuelos_Proximos_AerolineaVIP_Mongo.js` puede ejecutarse cuantas veces haga falta (`mongosh --file 03_Vuelos_Proximos_AerolineaVIP_Mongo.js`): crea solo los vuelos e itinerarios que falten desde hoy hasta 30 días adelante (`DIAS_ADELANTE`), sin vaciar colecciones ni tocar reservas o compras existentes.
- La aplicación **no crea ni migra bases de datos al iniciar**: `AerolineaCore_Identity` (SQL Server) y `AerolineaVIP_MongoBD` (MongoDB) deben existir previamente mediante los scripts de `database/`. Al iniciar, `Program.cs` solo ejecuta `await RolesUsuarios.InitializeRolesAsync(services)`, que crea o verifica de forma idempotente los roles, sus permisos CRUD y los usuarios semilla en SQL Server.

---

## 5. Seguridad, Roles Funcionales y Permisos CRUD (`RoleClaims`)

En `Roles/RolesUsuarios.cs` y `Program.cs` se implementó el modelo RBAC solicitado:

- **4 roles funcionales base:** `SuperUsuario`, `Administrador`, `Counter`, `Cliente` *(justificación frente al término «Pasajero» del enunciado general: en el diseño de dominio se utiliza el rol `Cliente` en Identity porque una sola cuenta autenticada de comprador —`Cliente`— puede gestionar reservas para múltiples acompañantes registrados en la colección `pasajeros` de MongoDB, evitando confundir al titular de cuenta con cada ocupante de asiento).*
- **Permisos CRUD desacoplados como `RoleClaims`** (`TipoClaimPermiso = "PermisoCRUD"` con valores `View`, `Create`, `Edit`, `Delete`):
  - `SuperUsuario`: `View`, `Create`, `Edit`, `Delete`
  - `Administrador`: `View`, `Create`, `Edit`, `Delete`
  - `Counter`: `View`, `Create`, `Edit`
  - `Cliente`: `View`
- **Políticas registradas en `Program.cs`:** `SoloSuperUsuario`, `SoloAdministrativos`, `AccesoCounter`, `PermisoView`, `PermisoCreate`, `PermisoEdit`, `PermisoDelete`.
- **Usuarios semilla y credenciales de prueba en SQL Server (`RolesUsuarios.InitializeRolesAsync`):**

| Rol | Usuario | Correo | Contraseña | Alcance principal |
| :--- | :--- | :--- | :--- | :--- |
| `SuperUsuario` | `superusuario` | `superusuario@altevia.com` | `SuperVip#2026` | Acceso total, Dashboard, creación/eliminación de roles y permisos CRUD |
| `Administrador` | `administrador` | `administrador@altevia.com` | `AdminVip#2026` | Dashboard, vuelos, aeronaves, pasajeros, reportes y gestión operativa |
| `Counter` | `counter01` | `counter@altevia.com` | `CounterVip#2026` | Asistencia presencial Counter, gestión de reservas, pagos y check-in |
| `Cliente` | `cliente01` | `cliente@altevia.com` | `ClienteVip#2026` | Búsqueda, reservas, pago simulado, comprobantes PDF, check-in y cancelaciones |
| `Cliente` (semilla MongoDB) | `mariana.cevallos` | `mariana.cevallos@ejemplo.com` | `ClienteVip#2026` | Titular de reservas iniciales (`7c1e4a20-0001-4b6e-9a01-000000000001`) |
| `Cliente` (semilla MongoDB) | `carlos.andrade` | `carlos.andrade@ejemplo.com` | `ClienteVip#2026` | Titular de reservas iniciales (`7c1e4a20-0002-4b6e-9a01-000000000002`) |
| `Cliente` (semilla MongoDB) | `diego.zambrano` | `diego.zambrano@ejemplo.com` | `ClienteVip#2026` | Titular de reservas iniciales (`7c1e4a20-0003-4b6e-9a01-000000000003`) |
| `Cliente` (semilla MongoDB) | `gabriela.herrera` | `gabriela.herrera@ejemplo.com` | `ClienteVip#2026` | Titular de reservas iniciales (`7c1e4a20-0004-4b6e-9a01-000000000004`) |
| `Cliente` (semilla MongoDB) | `luis.mendoza` | `luis.mendoza@ejemplo.com` | `ClienteVip#2026` | Titular de reservas iniciales (`7c1e4a20-0005-4b6e-9a01-000000000005`) |
- **Módulo MOD-11 (`GestionUsuariosPermisosController`):** Permite listar, buscar y filtrar usuarios; asignar roles; crear/editar/bloquear/eliminar usuarios (protegiendo la trazabilidad si existen reservas en MongoDB); y, exclusivamente para `SuperUsuario`, crear roles personalizados, modificar sus `RoleClaims` CRUD y eliminar roles personalizados sin usuarios asignados.

---

## 6. Autenticación Federada con Microsoft y Google (MOD-13)

El sistema ofrece dos proveedores externos de inicio de sesión, ambos registrados sobre ASP.NET Core Identity con el mismo patrón de configuración:

| Proveedor | Paquete NuGet | Claves de configuración | URI de redirección (desarrollo) | Registro de la aplicación |
| :--- | :--- | :--- | :--- | :--- |
| **Microsoft** | `Microsoft.AspNetCore.Authentication.MicrosoftAccount` `9.0.23` | `MicrosoftClientId`, `MicrosoftClientSecret` | `https://localhost:7179/signin-microsoft` | Azure Portal → *Registros de aplicaciones*, tipo de cuenta «cualquier directorio organizativo y cuentas personales de Microsoft» |
| **Google** | `Microsoft.AspNetCore.Authentication.Google` `9.0.*` | `GoogleClientId`, `GoogleClientSecret` | `https://localhost:7179/signin-google` | Google Cloud Console → *APIs y servicios* → *Credenciales* → ID de cliente OAuth (aplicación web) |

### Configuración en `Program.cs`
- **Microsoft** se registra siempre con `AddMicrosoftAccount`. Si las claves no están configuradas se usan placeholders (`CONFIGURAR_MICROSOFT_CLIENT_ID_EN_USER_SECRETS_O_ENV`), por lo que el botón aparece pero Microsoft rechaza el intento hasta cargar credenciales reales.
- **Google** se registra con `AddGoogle` **solo cuando ambas claves existen y no son placeholders** (variable `googleConfigurado`). Si faltan, el botón de Google no se muestra y el resto del sistema funciona normalmente.
- Las claves se leen de `builder.Configuration`, por lo que pueden venir de `appsettings.json`, de **User Secrets** (recomendado en desarrollo) o de variables de entorno. Las credenciales reales no deben guardarse en `appsettings.json` ni subirse al repositorio:
  ```powershell
  cd "Proyecto Aerolinea\MoldeMVC_Core\MoldeMVC_Core"
  dotnet user-secrets set "MicrosoftClientId" "<client-id-de-azure>"
  dotnet user-secrets set "MicrosoftClientSecret" "<secreto-de-azure>"
  dotnet user-secrets set "GoogleClientId" "<client-id>.apps.googleusercontent.com"
  dotnet user-secrets set "GoogleClientSecret" "<secreto-de-google>"
  ```
- La aplicación debe ejecutarse con el perfil **`https`** (`https://localhost:7179`), porque las cookies de correlación de OAuth requieren HTTPS y la URI de redirección registrada en ambos proveedores usa ese puerto.

### Flujo de inicio de sesión externo (`ExternalLogin.cshtml.cs`)
1. `Login.cshtml` y `Register.cshtml` recorren `GetExternalAuthenticationSchemesAsync()` y muestran un botón «Continuar con …» por cada proveedor activo. Los textos de ambas páginas se generan con los nombres de los proveedores configurados (por ejemplo, «Inicie sesión con su cuenta de Microsoft o Google»), sin mencionar un proveedor fijo.
2. `OnPost` envía al usuario al proveedor elegido (`ChallengeResult`) y `OnGetCallbackAsync` recibe la respuesta.
3. Si la cuenta externa ya está vinculada en `AspNetUserLogins`, se inicia sesión directamente (respetando el bloqueo de cuentas por `Lockout`).
4. Si es la primera vez, se crea el usuario en SQL Server con el correo como nombre de usuario, se le asigna **automáticamente el rol `Cliente`**, se guardan los **nombres y apellidos** que entrega el proveedor (`ClaimTypes.GivenName` / `ClaimTypes.Surname`, mediante `Data/NombreUsuario.cs`) y se vincula el login externo a la cuenta.
5. En la barra de navegación (`_LoginPartial.cshtml`) se muestra el nombre completo del usuario cuando está disponible y, si no, su nombre de usuario.
6. Desde *Mi Cuenta → Inicios de sesión externos* (`Manage/ExternalLogins`) el usuario puede vincular o quitar proveedores adicionales.

---

## 7. Política de Contraseñas y Seguridad en el Registro Público

- **Política de contraseñas (`AddDefaultIdentity` y páginas de registro):**
  - Mínimo 8 caracteres (`RequiredLength = 8`)
  - Al menos una mayúscula (`RequireUppercase = true`)
  - Al menos una minúscula (`RequireLowercase = true`)
  - Al menos un dígito (`RequireDigit = true`)
  - Al menos un carácter especial (`RequireNonAlphanumeric = true`)
  - Bloqueo por 5 intentos fallidos durante 5 minutos (`Lockout`).
- **Blindaje del registro público (`/Identity/Account/Register`):**
  - Para visitantes anónimos o usuarios no `SuperUsuario`, el selector visual únicamente ofrece la opción `Cliente`.
  - En el servidor (`Register.cshtml.cs`), `OnPostAsync` fuerza `rolFinal = RolesUsuarios.RolCliente` para público general y rechaza cualquier manipulación del campo `Input.RolSeleccionado` (ej. envío forzado de `SuperUsuario` o `Administrador`).
- **Nombres y apellidos del usuario:** los campos obligatorios `Nombres` y `Apellidos` del registro se guardan como claims estándar de Identity (`GivenName` y `Surname`) en la tabla `AspNetUserClaims`, mediante `Data/NombreUsuario.cs`, sin modificar el esquema de la base de datos. La misma clase guarda los nombres que entregan Microsoft o Google en el login federado.

---

## 8. Programación Asíncrona y Auditoría Estática Realizada

Se ejecutó una inspección automatizada sobre todos los archivos `.cs` y `.cshtml` de `MoldeMVC_Core\MoldeMVC_Core` (`162` archivos inspeccionados, excluyendo `bin/` y `obj/`):

| Criterio auditado | Resultado observado |
| :--- | :--- |
| Archivos `*ViewModel*` | **0** |
| Referencias a `ViewModel` en `.cs` y `.cshtml` | **0** |
| Carpetas prohibidas (`Persistence`, `Repositories`, `Validaciones`, `ViewModels`) | **0** |
| Uso de `ViewData` en todo el proyecto | **0** |
| Uso de `ViewBag` en todo el proyecto | **0** |
| Uso de `TempData` en `Controllers/`, `Views/`, `Models/` y páginas personalizadas (`Login`, `Register`, `ExternalLogin`, `ForgotPassword`, `Logout`) | **0** (únicamente permanecen 16 `[TempData] StatusMessage` propios de la plantilla base de `Identity/Account/Manage/*`, `ConfirmEmail` y `ConfirmEmailChange`) |
| Llamadas bloqueantes (`.Result`, `.Wait(`, `.GetAwaiter().GetResult()`, `.Migrate()`) | **0** |
| Métodos públicos síncronos en `Controllers/` | **0 acciones síncronas** (únicamente constructores de controladores) |

En reemplazo de `TempData`, las redirecciones con retroalimentación transportan mensajes explícitos por parámetros de ruta/consulta (`mensajeExito`, `mensajeError`, `mensajeAdvertencia`) asignados directamente sobre el modelo de entidad devuelto a la vista.

---

## 9. Diseño Visual ALTÉVIA y Mapeo de los Wireframes (21 Pantallas + MOD-11/12/13)

La estructura visual, disposición de controles, tablas, indicadores de progreso de 4 pasos (`_PasosCompra.cshtml`), tarjetas de resultados (`_TarjetaVuelo.cshtml`), modales de confirmación, pestañas administrativas y distribución de la cabina Embraer Phenom 300E (`_MapaAsientos.cshtml`: filas `1D`–`4D`, `2I`–`4I`, puerta, mesas y pasillo central con colores verde disponible, morado reservado, rojo ocupado y borde negro seleccionado) siguen el documento oficial `Wireframes_21_Interfaces_Aerolinea_VIP`. Sobre esa arquitectura funcional se aplicó la identidad estética ALTÉVIA (`#0B1B3D`, `#071231`, `#C9A96E`, `#F7F4EC`, `#3C4B6E`, tipografías `Montserrat` y `Open Sans`, logotipo SVG `wwwroot/img/logo.svg`).

| Módulo / Pantalla | Implementación |
| :--- | :--- |
| Inicio / Home y Búsqueda rápida | `HomeController.Index` → `Views/Home/Index.cshtml` (`@model Vuelo`) |
| Login tradicional + Login Federado Microsoft y Google (MOD-13) | `Areas/Identity/Pages/Account/Login.cshtml(.cs)` y `ExternalLogin.cshtml(.cs)` |
| Registro público seguro (MOD-01) | `Areas/Identity/Pages/Account/Register.cshtml(.cs)` |
| Recuperación de clave y estados Identity | `ForgotPassword.cshtml(.cs)`, `Logout.cshtml.cs`, `AccessDenied.cshtml`, `Lockout.cshtml`, `Manage/*` |
| Consulta de vuelos y frecuencias (MOD-02 / Pantalla 6) | `VuelosController.Buscar`, `VuelosController.Resultados` → `Buscar.cshtml`, `Resultados.cshtml`, `_TarjetaVuelo.cshtml` |
| Disponibilidad y mapa de cabina (Pantalla 7) | `VuelosController.Disponibilidad` → `Disponibilidad.cshtml`, `_MapaAsientos.cshtml` |
| Selección temporal de asientos (Pantalla 8) | `ReservasController.SeleccionAsiento` → `SeleccionAsiento.cshtml` (`@model Reserva`) |
| Registro de datos de pasajeros (Pantalla 9) | `ReservasController.Pasajeros` → `Pasajeros.cshtml` (`@model Reserva`, `Pasajero[]`) |
| Resumen y confirmación de reserva (Pantalla 10) | `ReservasController.Confirmar` → `Confirmar.cshtml` (`@model Reserva`) |
| Pago simulado con tarjetas SVG (Pantalla 11) | `ComprasController.Pagar` → `Compras/Pagar.cshtml` (`@model Compra`) |
| Confirmación de compra / operación (Pantalla 12) | `ComprasController.Confirmacion` → `Compras/Confirmacion.cshtml` (`@model Compra`) |
| Mis reservas del cliente (Pantalla 13) | `ReservasController.MisReservas` → `MisReservas.cshtml` (`@model Reserva`) |
| Detalle, gestión y cancelación de reserva (Pantalla 14) | `ReservasController.Gestionar` / `SolicitarCancelacion` → `Gestionar.cshtml` (`@model Reserva`) |
| Check-in en línea (MOD-07 / Pantalla 15) | `CheckInController.Index` / `Buscar` / `Confirmar` → `CheckIn/Index.cshtml` (`@model Asignacion`) |
| Comprobantes académicos y descarga PDF (MOD-08 / Pantalla 16) | `ComprobantesController.Index` / `DescargarPdf` → `Comprobantes/Index.cshtml` (`@model Compra`) |
| Asistencia de Counter (MOD-09) | `CounterController.Index` → `Counter/Index.cshtml` (`@model Reserva`) |
| Dashboard Operacional (MOD-12 / Pantalla 17) | `AdminController.Index` → `Admin/Index.cshtml` (`@model DatosEmisor`) |
| Administración de vuelos (Pantalla 18) | `AdminController_Vuelos.cs` → `Admin/Vuelos.cshtml`, `CrearVuelo.cshtml`, `EditarVuelo.cshtml`, `DetalleVuelo.cshtml`, `EliminarVuelo.cshtml` (`@model Vuelo`) |
| CRUD de itinerarios con escala | `ItinerariosController.cs` → `Itinerarios/Index`, `Create`, `Edit`, `Details`, `Delete` (`@model Itinerario`) |
| Administración de aeronaves (Pantalla 19 · CRUD completo) | `AeronavesController.cs` → `Aeronaves/Index`, `Create`, `Edit`, `Details`, `Delete` (`@model Aeronave`); `/Admin/Aeronaves` redirige a este módulo |
| CRUD de catálogos administrables (Aeropuertos, Rutas, Catálogos) | `AeropuertosController.cs`, `RutasController.cs`, `CatalogosController.cs` → carpetas `Aeropuertos/`, `Rutas/`, `Catalogos/` con `Index`, `Create`, `Edit`, `Details`, `Delete` |
| Gestión de pasajeros, reservas y usuarios (Pantalla 20) | `AdminController.Gestion` → `Admin/Gestion.cshtml`, `CrearPasajero.cshtml`, `EditarPasajero.cshtml`, `DetallePasajero.cshtml`, `EliminarPasajero.cshtml` (`@model Pasajero`) |
| Consultas y reportes + exportación CSV (Pantalla 21) | `AdminController_Reportes.cs` → `Admin/Reportes.cshtml`, `ExportarReporteCsv` (`@model DatosEmisor`) |
| Gestión de Usuarios y Permisos RBAC (MOD-11) | `GestionUsuariosPermisosController.cs` + `_Roles.cs` → `Index.cshtml`, `CrearUsuario.cshtml`, `EditarUsuario.cshtml` (`@model UsuarioSistema`) |

---

## 10. Reglas de Negocio Implementadas

- **Restricción estricta de fechas y vuelos pasados (`Vuelo.EsPasado`):** No se permite consultar disponibilidad, ingresar al detalle/mapa, seleccionar asientos ni confirmar reservas sobre vuelos cuya fecha de operación sea anterior a `DateTime.Today` o cuya fecha/hora de salida del día en curso ya haya transcurrido. La restricción se aplica en UI (`min` en calendarios y botón deshabilitado `Vuelo finalizado`), en `VuelosController` (`Buscar`, `Resultados`, `Disponibilidad`), en todo el flujo de `ReservasController` (`SeleccionAsiento`, `Pasajeros`, `Confirmar`), en `CounterController.Index` y en `AdminController_Vuelos.cs` (`GenerarVuelos` y `CrearVuelo`).
- **Capacidad y distribución física de cabina ejecutiva (`DP-11`):** Cada aeronave Embraer Phenom 300E dispone de 7 asientos exactos (`1D`, `2D`, `2I`, `3D`, `3I`, `4D`, `4I`, omitiendo `1I` por puerta principal). La ocupación considera asignaciones en estado `PENDIENTE` y `CONFIRMADA`.
- **Ventana de preparación de aeronaves (`DP-03`):** Se exige un margen mínimo de 2 horas entre vuelos de una misma aeronave (`1h` previa + `1h` posterior) en programación manual, automática (`GenerarVuelos`) y auditoría operativa (`DetectarConflictosAeronaves`), exceptuando únicamente los pares que conforman una escala integral `UIO ↔ GYE ↔ GPS` de 1 hora exacta (`DP-10`).
- **Retención y expiración automática de reservas (`DP-07`):** Al confirmar una reserva sin pago se crea en `PENDIENTE` con `fechaExpiracion` a **2 horas exactas** desde la confirmación (`AddHours(2)`); antes de consultas operacionales o pasos críticos, `ExpirarReservasVencidasAsync()` libera asientos expirados a `EXPIRADA`.
- **Bloqueo comercial `GYE ↔ GPS` y escala integral `UIO ↔ GPS` (`DP-09`, `DP-10`):** No se comercializan vuelos individuales entre Guayaquil (`GYE`) y Galápagos (`GPS`); `GPS` se ofrece únicamente como itinerario integral `UIO ↔ GPS` con escala fija de 1 hora en `GYE`, operado por la **misma aeronave** y exigiendo en servidor (`tramo2Id` / `ValidarSeleccionAsientosAsync`) y en UI (`SeleccionAsiento.cshtml`) el **mismo número de asiento continuo** en ambos tramos.
- **Control de concurrencia en la confirmación de asientos:** `ReservasController_Flujo.cs` serializa la etapa final de `Confirmar` con un `SemaphoreSlim` (`BloqueoConfirmacionAsientos`). Dentro de esa sección se revalida la disponibilidad contra MongoDB y se insertan reserva y asignaciones, de modo que dos usuarios que confirman al mismo tiempo no pueden quedarse con el mismo asiento. Ante un fallo de inserción se aplica compensación (se eliminan la reserva y las asignaciones parciales).
- **Validación de identidad del pasajero:** `CedulaEcuatorianaAttribute` y `Pasajero.ValidarDatosBasicos` validan dígito verificador Módulo 10 ecuatoriano para cédula o formato alfanumérico para pasaporte, además de evitar duplicados dentro de la misma reserva o vuelo.
- **Tarifa plana y simulación de pagos (`DP-04`, `DP-06`):** Tarifas fijas sin ajuste dinámico en USD (`$450 USD` continental, `$650 USD` insular). El servidor recalcula el importe total desde las asignaciones; tarjetas válidas terminadas en `0000` registran intento `RECHAZADO` manteniendo la reserva en `PENDIENTE` (conservando solo método, marca y últimos 4 dígitos), mientras cualquier otra tarjeta válida aprueba (`APROBADO`), marca la compra `PAGADA`, confirma reserva y asignaciones (`CONFIRMADA`), y genera comprobantes `CONFIRMACION` (`CNF-...`) y `FACTURA` (`ACAD-...`).
- **Generación de PDF binario nativo (`DP-05`):** `ComprobantePdfBuilder` construye documentos PDF `%PDF-1.4` académicos con la leyenda de `DatosEmisor`, descargables desde `/Comprobantes/DescargarPdf`.
- **Ventana estricta de check-in y cancelación con penalización (`DP-08`, `DP-12`):** `EvaluarVentanaCheckInDP12` habilita el check-in exclusivamente entre **48 horas y 2 horas antes de la salida programada** para asignaciones `CONFIRMADA` sin check-in previo ni vuelo cancelado. Las cancelaciones del cliente solo se permiten hasta **24 horas antes del vuelo** (Counter y Administración pueden asistir dentro de ese plazo). Para todos los roles se bloquea la cancelación cuando la reserva incluye un vuelo que ya salió o está `COMPLETADO`, o cuando algún pasajero ya completó el check-in (`MotivoNoCancelablePorVueloOCheckIn`); en esos casos el botón de cancelación no se ofrece en `Gestionar.cshtml` y se muestra el motivo. Las cancelaciones válidas liberan los asientos de forma irreversible (`CANCELADA`), anulan la compra y emiten automáticamente una Nota de Crédito académica (`NOTA_CREDITO`, `NC-ACAD-...`) con **retención del 20% por penalización** y **80% de crédito académico neto**.

---

## 11. Resultados de Compilación, Auditoría Estática y Pruebas E2E

### Compilación final
Comando ejecutado tras la última edición de código fuente:
```powershell
dotnet build "Proyecto Aerolinea\MoldeMVC_Core\MoldeMVC_Core\MoldeMVC_Core.csproj" --no-restore -m:1 /nodeReuse:false /p:UseSharedCompilation=false
```
- **Resultado:** `Compilación correcta. 0 Advertencia(s), 0 Errores` (`Tiempo transcurrido 00:00:08.00` tras la incorporación del CRUD completo de entidades administrables y fechas dinámicas `DateTime.Today`).
- **Auditoría estática posterior al último cambio (`162` archivos `.cs` y `.cshtml` inspeccionados):** `VM_FILES=0`, `VM_REFS=0`, `VIEWDATA=0`, `VIEWBAG=0`, `TEMPDATA_APP=0` (`TEMPDATA_ALL=16` exclusivos en `Manage/*` y `ConfirmEmail*`), `BLOCKING=0`.

> **Nota sobre la versión del 30 de noviembre:** la compilación y las 45 pruebas E2E descritas en esta sección se ejecutaron sobre la versión del 28 de noviembre. Los cambios posteriores (login con Google, bloqueo de cancelaciones, control de concurrencia y nombres de usuario) se revisaron mediante lectura del código; las pruebas que deben repetirse sobre la versión final se listan en la sección 11.1.

### Pruebas funcionales y E2E en vivo contra Kestrel (`http://127.0.0.1:5199`)
Se ejecutó la batería automatizada HTTP con sesión de cookies y tokens antifalsificación (`__RequestVerificationToken`) tras reiniciar la base MongoDB desde los scripts oficiales (`01_Estructura_AerolineaVIP_Mongo.js` + `02_Datos_AerolineaVIP_Mongo.js`) frente a la aplicación conectada a SQL Server (`AerolineaCore_Identity`) y MongoDB (`AerolineaVIP_MongoBD`) locales: **45 de 45 verificaciones aprobadas (`PASS`)**:

1. **Bloqueo de fechas pasadas y rutas comerciales (`DP-09`, `DP-10`):** Inicio de Kestrel (`HTTP 200`), `/` (`ALTÉVIA`), `/Vuelos/Buscar`; bloqueo real al buscar fecha pasada (`2026-11-02`), bloqueo directo a `/Vuelos/Disponibilidad/6a0005000000000000000020` y `/Reservas/SeleccionAsiento/6a0005000000000000000020?pasajeros=1`; bloqueo comercial `DP-09` sobre tramo individual `GYE → GPS`; búsqueda futura directa directamente sobre vuelos del seed dinámico (`UIO → MEC`, `2026-11-30`, vuelo `6a00050000000000000003e9`); búsqueda futura integral con escala `UIO → GPS` (domingo `2026-12-06`, escala fija de 1 hora en GYE con misma aeronave); rechazo en servidor (`DP-10`) al enviar asientos distintos entre tramos (`1` vs `2` sobre `tramo2Id=6a00050000000000000003fd`); y mapa Phenom 300E en `/Vuelos/Disponibilidad` (`1D`–`4I`).
2. **Identidad, registro y seguridad:** `/Identity/Account/Login` con botón de Microsoft; `/Identity/Account/Register` con rol público restringido exclusivamente a `Cliente`; rechazo de contraseña débil (`abc123`); rechazo de escalamiento manipulado (`RolSeleccionado=SuperUsuario`); registro público válido (`Cliente`) bloqueado (`AccessDenied`) ante `/Admin/Index` y `/GestionUsuariosPermisos/Index`.
3. **Administración, CRUD completo, RBAC y Reportes (`superusuario`):** Autenticación y redirección a `/Admin`; Dashboard KPIs (`GET /Admin/Index`); bloqueo de `GenerarVuelos` sobre fechas pasadas (`2026-11-01..2026-11-05`) y ejecución sobre rango futuro (`2026-11-29..2026-12-15`); limpieza del usuario temporal en `/GestionUsuariosPermisos/Index`; ciclo completo RBAC en SQL Server (`CrearRol` `RolPruebaE2E`, `ActualizarPermisosRol` a `View, Edit`, `EliminarRol`); cargas `HTTP 200` y ciclos CRUD completos (Creación + Eliminación limpia) en `/Admin/Aeronaves` (`AV-99`), `/Admin/Aeropuertos` (`XZZ`), `/Admin/Rutas` (`GPS → UIO`) y `/Admin/Catalogos` (`E2E_TMP`); carga `HTTP 200` en `/Admin/Vuelos?tab=itinerarios`, `/Admin/Gestion`, `/Admin/Reportes`, `/Counter/Index` y exportación CSV (`/Admin/ExportarReporteCsv`, `Content-Type: text/csv`).
4. **Flujo E2E completo de cliente (`cliente01`) con políticas `DP-06`, `DP-07`, `DP-08`, `DP-12`:** `SeleccionAsiento` (asiento 1 en vuelo `6a00050000000000000003e9`) → `Pasajeros` (cédula `1710034065`) → `Confirmar` (reserva `RV00000014` en estado `PENDIENTE` con retención exacta de **2 horas** `DP07_2h=True`) → pago simulado rechazado (`0000` → `RECHAZADO`) → pago simulado aprobado (`4111...1111` → `APROBADO`/`PAGADA`/`CONFIRMADA`) → descarga PDF (`/Comprobantes/DescargarPdf`, `CNF-000011`, 1,536 bytes, cabecera `%PDF-1.4`) → check-in en línea dentro de ventana `48h..2h` (`Check-in completado`) → solicitud de cancelación (`24h` previas) con emisión automática de Nota de Crédito académica (`NC-ACAD-...`) reflejando retención del **20%** y saldo neto del **80%**.

---

### 11.1 Pruebas a repetir sobre la versión del 30 de noviembre

| # | Prueba | Resultado esperado |
| :--- | :--- | :--- |
| 1 | `dotnet build` del proyecto | `0 Errores` (incluye el nuevo paquete `Microsoft.AspNetCore.Authentication.Google`) |
| 2 | `/Identity/Account/Login` con perfil `https` | Aparecen los botones «Continuar con Microsoft» y «Continuar con Google» |
| 3 | Login con una cuenta Google nueva | Se crea el usuario con rol `Cliente`; la barra muestra su nombre y apellido |
| 4 | Login con una cuenta Microsoft nueva | Igual que el punto 3 |
| 5 | Segundo ingreso con la misma cuenta externa | Inicia sesión directamente, sin pantalla de confirmación |
| 6 | Registro tradicional con nombres y apellidos | La barra muestra el nombre completo (claims `GivenName` / `Surname` en `AspNetUserClaims`) |
| 7 | Cancelar una reserva cuyo vuelo ya salió (p. ej. reservas semilla de octubre) | Se rechaza con «incluye un vuelo que ya salió» y el botón no aparece |
| 8 | Cancelar una reserva con check-in completado | Se rechaza con «el pasajero ya realizó el check-in» |
| 9 | Dos usuarios confirman el mismo asiento casi al mismo tiempo | Solo uno lo obtiene; el otro vuelve a la selección de asientos con el aviso correspondiente |
| 10 | Batería E2E original (45 casos) | Sigue aprobada |

---

## 12. Incidencias Encontradas y Soluciones Aplicadas

1. **Bloqueo de proceso en `dotnet build` en segundo plano:** Al compilar sin desactivar reutilización de nodos, los procesos de MSBuild/VBCSCompiler mantuvieron abierta la sesión de consola pese a que el build ya había terminado en 12.43 s. Se solucionó incorporando `/nodeReuse:false /p:UseSharedCompilation=false` en las compilaciones subsecuentes, logrando cierres en 3.41 s.
2. **Validación de `numeroAsiento` en `CheckInController.Buscar`:** Al migrar `CheckIn` al modelo directo `Asignacion`, el filtro de búsqueda recibía `numeroAsiento = 0` por defecto y activaba `[Range(1, 7)]` de `AsignacionMetadata`. Se resolvió ejecutando `ModelState.Remove(nameof(Asignacion.numeroAsiento))` en la acción `Buscar`, preservando la validación `[Range(1, 7)]` para operaciones de asignación real.
3. **Nomenclatura explícita en formularios GET de filtro:** Al sustituir los ViewModels por entidades con propiedades de filtro (`FiltroFechaDesde`, `FiltroBuscar`, `OrigenBusqueda`), los formularios `method="get"` mantuvieron atributos `name="..."` explícitos coincidentes con los parámetros de acción del controlador para garantizar el enlazamiento automático en consultas y paginación.
4. **Restricción del sandbox en sockets `127.0.0.1`:** El entorno aislado bloqueó conexiones locales (`EACCES 127.0.0.1:27017`) y lecturas de configuración global de NuGet; se resolvió compilando en modo `--no-restore` dentro del sandbox y ejecutando la suite HTTP E2E fuera del sandbox contra los servicios locales.

5. **Cancelación de reservas de vuelos ya realizados (revisión del 30 de noviembre):** la regla de 24 horas solo se evaluaba cuando la salida estaba en el futuro, por lo que una reserva de un vuelo ya realizado podía cancelarse y generar Nota de Crédito. Se agregó `MotivoNoCancelablePorVueloOCheckIn` en `ReservasController_Validaciones.cs`, aplicado tanto en `SolicitarCancelacion` como en `PoblarGestionarReservaAsync`, que bloquea la cancelación si algún vuelo ya salió o está `COMPLETADO`, o si algún pasajero completó el check-in.
6. **Asignación simultánea del mismo asiento:** la colección `asignaciones` no tiene índice único por vuelo y asiento, así que dos confirmaciones simultáneas podían pasar la validación a la vez. Se serializó la confirmación con `SemaphoreSlim` en `ReservasController_Flujo.cs`.
7. **Nombres y apellidos del registro no se guardaban:** el formulario los exigía pero `IdentityUser` no tiene esos campos. Se creó `Data/NombreUsuario.cs`, que los guarda como claims `GivenName` y `Surname` en el registro tradicional y en el federado, y `_LoginPartial.cshtml` muestra el nombre completo.
8. **Textos atados a Microsoft:** `Login.cshtml`, `Register.cshtml` y `ExternalLogin.cshtml.cs` mencionaban solo «Microsoft Entra ID» o «Usuario Microsoft». Ahora los textos se generan a partir de los proveedores activos.
9. **Segundo proveedor federado:** se agregó Google con el mismo patrón que Microsoft (claves en configuración y registro en `Program.cs`), habilitándolo solo cuando sus credenciales están configuradas.

---

## 13. Evaluación Frente a Decisiones y Alcance

### A. Directrices técnicas del Segundo Parcial y alcance acordado

| Directriz confirmada | Estado cumplido |
| :--- | :--- |
| Utilizar exactamente las 11 colecciones de MongoDB (sin crear 14) | Cumplido en `AerolineaMongoContext` y `database/`: las 14 tablas catálogo del modelo relacional original se unificaron en la colección `catalogos`, totalizando exactamente **11 colecciones**. |
| Rol `Cliente` vs denominación «Pasajero» y registro público restringido | Se mantiene el rol `Cliente` en Identity para el titular de la cuenta (quien reserva para uno o varios `Pasajero` en MongoDB); el registro público asigna exclusivamente `Cliente`. |
| Login federado con Microsoft (requisito) y Google (segunda opción) | Cumplido: ambos proveedores se configuran por claves (`MicrosoftClientId/Secret`, `GoogleClientId/Secret`) leídas en `Program.cs`; Google se activa solo si sus claves están configuradas. Las credenciales reales se cargan con User Secrets o variables de entorno. |
| Política de contraseñas segura (mín. 8 caracteres, mayús, minús, número, símbolo) | Cumplido en `AddDefaultIdentity` y registro/gestión de usuarios. |
| CRUD administrables completos con `_Layout.cshtml` | Cumplido para Vuelos, Itinerarios, Aeronaves, Aeropuertos, Rutas, Catálogos, Pasajeros, Usuarios y Roles (sin ViewModels). |
| Identidad visual ALTÉVIA, 100% asíncrono, sin `ViewData`/`ViewBag`/`TempData` | Cumplido y auditado (`162` archivos: `0` ViewModels, `0` `ViewData`, `0` `ViewBag`, `0` `TempData` en código de aplicación). |
| Empaquetado limpio para entrega (`.gitignore` y exclusión en ZIP) | Creado `.gitignore` excluyendo `bin/`, `obj/`, `.vs/`, `packages/`, `*.zip` y secretos locales. |
| Sin proyecto XUnit en esta entrega; verificación funcional vía web app | Cumplido con batería automatizada HTTP E2E de **45 casos reales aprobados**. |

### B. Evaluación de Decisiones Pendientes del Primer Parcial (`DP-01` a `DP-15`)

| Código | Política resumida | Resultado observado al implementarla | Impacto en diseño y desarrollo |
| :--- | :--- | :--- | :--- |
| **DP-01** | Operación en Galápagos exclusiva hacia el Aeropuerto Ecológico Seymour (`GPS`, Baltra). | La base MongoDB y las validaciones de rutas/búsqueda operan exclusivamente con `GPS` como destino insular habilitado (`RG-01`). | Se unificó la taxonomía de aeropuertos y filtros de origen/destino para evitar referencias ambiguas (`SCY`) en formularios y seeders. |
| **DP-02** | Asignación dinámica de las 3 aeronaves Embraer Phenom 300E según disponibilidad y mantenimiento (`RG-02`). | `AdminController_Vuelos` (`DetectarConflictosAeronaves`) y `AdminController_Aeronaves` validan asignación y estados operativos. | Se incorporó CRUD completo de flota (`CrearAeronave`, `EditarAeronave`, `EliminarAeronave`) y verificación de disponibilidad en Pantallas 18–19. |
| **DP-03** | Ventana mínima de **2 horas** entre vuelos (`1h` previa + `1h` posterior) por aeronave. | `TienenConflictoTurnaroundDP03` y `EsContinuacionEscalaGYE` validan `GenerarVuelos`, edición/creación manual y matriz de conflictos, exceptuando la escala fija `1h` de `DP-10`. | Centralización de lógica temporal en `AdminController_Vuelos.cs` evitando superposiciones silenciosas en programación semanal. |
| **DP-04** | Moneda `USD` y tarifas planas (`$450` continental, `$650` insular) sin ajuste dinámico (`RG-04`). | Todas las búsquedas, resúmenes y recálculos de compra aplican la tarifa referencial constante del documento de ruta/vuelo en USD. | Simplificó el cálculo de totales e impidió manipulación de precios desde el navegador. |
| **DP-05** | Comprobantes meramente académicos sin facturación electrónica ni desglose tributario SRI (`RG-05`). | Los PDF generados por `ComprobantePdfBuilder` y vistas muestran la leyenda académica de `DatosEmisor` sin IVA ni clave SRI. | Diseño uniforme para documentos `CONFIRMACION`, `FACTURA` y `NOTA_CREDITO` en formato PDF binario `%PDF-1.4`. |
| **DP-06** | Módulo interno de pago simulado guardando solo referencia mínima (últimos 4 dígitos; rechazo en `0000`, `RG-06`). | Probado en E2E: tarjeta `...0000` registra intento `RECHAZADO`; tarjeta válida aprueba (`APROBADO`) y guarda únicamente método, marca y 4 dígitos. | Se omitió persistencia de CVV o fechas de vencimiento en MongoDB cumpliendo seguridad de datos de prueba. |
| **DP-07** | Expiración automática de reservas `PENDIENTE` tras **2 horas exactas** (`RG-07`). | Confirmado en E2E (`POST /Reservas/Confirmar` muestra `2 horas` y registra `fechaExpiracion = UtcNow.AddHours(2)`). | Se actualizaron vistas (`Confirmar.cshtml`), modelo (`Reserva_PARTIAL.cs`) y expiración automática `ExpirarReservasVencidasAsync`. |
| **DP-08** | Cancelación permitida hasta **24 horas antes**, liberación irreversible (`RG-08`) y Nota de Crédito con **20% de penalización** (**80% neto**). | Confirmado en E2E (`RV00000014`): bloqueo <24h en servidor, `NC-ACAD-...` con retención 20% y neto 80% en UI/PDF. Nota de estados: las asignaciones quedan en `CANCELADA` (al cancelar) y `LIBERADA` (al expirar), equivalentes a «Liberada» del documento pues ambas devuelven el asiento a disponible (verde). | Se extendieron `ComprobanteResumen`, `ComprobantePdfBuilder`, `Gestionar.cshtml` y `Comprobantes/Index.cshtml`, filtrando ocupación en `ObtenerAsignacionesQueOcupanAsync` solo para `PENDIENTE` y `CONFIRMADA`. |
| **DP-09** | Prohibida la venta individual de tramos `GYE ↔ GPS`; Galápagos solo como bloque integral `UIO ↔ GPS` (`RG-09`). | Confirmado en E2E (`DP-09 Block standalone GYE->GPS` redirige y bloquea acceso directo a `GYE ↔ GPS`). | Se filtraron destinos dinámicos (`HomeController`), `VuelosController_Validaciones`, `VuelosController` y `ReservasController_Flujo`. |
| **DP-10** | Escala fija de **1 hora** en `GYE`, **misma aeronave** y **mismo asiento** en ambos tramos `UIO ↔ GYE ↔ GPS` (`RG-10`). | Confirmado en E2E (`DP-10 Reject mismatched scale seats (1 vs 2)` con `tramo2Id=6a00050000000000000003fd` rechazado). | Se propagó `tramo2Id` en URL/formularios y se sincronizó selección/bloqueo de cabina tanto en JS (`SeleccionAsiento.cshtml`) como en servidor (`ReservasController_Validaciones.cs`). |
| **DP-11** | Distribución ejecutiva fija de **7 asientos**: `1D, 2D, 2I, 3D, 3I, 4D, 4I` (`1I` omitido por puerta, `RG-11`). | Confirmado en E2E (`Disponibilidad` y `SeleccionAsiento` renderizan exactamente las 7 posiciones `1D`–`4I`). | Estándar único en `_MapaAsientos.cshtml`, `Vuelo_PARTIAL.cs` y validaciones `Range(1, 7)` de `Asignacion`. |
| **DP-12** | Check-in habilitado únicamente desde **48 horas hasta 2 horas antes** de la salida programada (`RG-12`). | Confirmado en E2E dentro de ventana `48h..2h` (`UIO → MEC`, `2026-11-30 09:00`); fuera de rango el servidor impide marcar check-in. | Se añadió `EvaluarVentanaCheckInDP12` en `CheckInController.cs` e indicadores visuales de elegibilidad en `CheckIn/Index.cshtml`. |
| **DP-13** | Rol `Counter` limitado a asistencia de cliente; restringido de administración/flota/rutas (Pantallas 17–21, `RG-13`). | `CounterController` protegido con `[Authorize(Roles = RolesUsuarios.RolCounter + "," + RolesUsuarios.RolAdministrador + "," + RolesUsuarios.RolSuperUsuario)]`; `/Admin/*` protegido con `[Authorize(Policy = "SoloAdministrativos")]`. | Separación explícita de autorización mediante atributos `[Authorize(Roles = ...)]` y menús diferenciados en `_Layout.cshtml` conforme a `RG-13`. |
| **DP-14** | Continuidad operativa, backups diarios en la nube (`RPO 24h`) y comportamiento transaccional ACID (`RG-14`). | Operación simulada en entorno local con scripts idempotentes en `database/`. Nota técnica: la instancia local standalone de MongoDB (sin Replica Set) **no utiliza transacciones multidocumento (`StartSession`/`WithTransaction`)**; la consistencia se asegura mediante validaciones previas asíncronas. | La migración a MongoDB Replica Set / transacciones ACID y respaldos automatizados en Azure (`RPO 24h`) se documentan para la fase de despliegue a producción. |
| **DP-15** | Normativa aeronáutica (`DGAC`), facturación (`SRI`) e identificación obligatoria del pasajero (`RG-15`). | Captura obligatoria validada en servidor y cliente (`[Required]` y `CedulaEcuatorianaAttribute` sobre `Pasajero.numeroDocumento` y formato de pasaporte); integración externa DGAC/SRI simulada con `DatosEmisor`. | Sin dependencias bloqueantes de APIs gubernamentales externas en esta entrega académica, garantizando trazabilidad documental mínima en cada asiento. |

---

## 14. Limitaciones y Pasos Recomendados de Configuración

- **Credenciales de Microsoft y Google:** antes de probar el login federado se deben registrar las aplicaciones en Azure Portal y en Google Cloud Console (URIs `https://localhost:7179/signin-microsoft` y `https://localhost:7179/signin-google`) y cargar las cuatro claves con User Secrets (ver sección 6). En el ZIP de entrega, `appsettings.json` debe contener únicamente placeholders. Mientras la pantalla de consentimiento de Google esté en modo «Prueba», solo pueden ingresar los correos agregados como usuarios de prueba.
- **Concurrencia de asientos:** el `SemaphoreSlim` protege la confirmación dentro de una sola instancia de la aplicación, que es el escenario de esta entrega. Para un despliegue con varias instancias se recomienda un índice único parcial en MongoDB 6.0 o superior: `db.asignaciones.createIndex({ vueloId: 1, numeroAsiento: 1 }, { unique: true, partialFilterExpression: { estado: { $in: ["PENDIENTE", "CONFIRMADA"] } } })`.
- **Recuperación de acceso (`ForgotPassword` / `IEmailSender`):** El controlador de Identity genera correctamente tokens de restablecimiento y aplica limitación de reintento por sesión, delegando el envío a `IEmailSender`; en ambiente local académico no se configura servidor SMTP externo.
- **Vuelos futuros en nueva instalación:** El script `database/02_Datos_AerolineaVIP_Mongo.js` incluye generación automática de 14 días futuros desde la fecha de ejecución (`+44 vuelos` y `+14 itinerarios`); además, desde `/Admin/Vuelos` (`administrador` / `superusuario`) es posible generar más programación futura por frecuencias.
- **Reserva de prueba E2E:** La prueba funcional en vivo más reciente registró, pagó, realizó check-in y canceló la reserva `RV00000014` sobre el vuelo futuro `6a00050000000000000003e9` (`UIO → MEC`) con su respectiva Nota de Crédito académica (`80%` neto / `20%` retención), dejando su asiento liberado nuevamente en estado `CANCELADA`.
- **Empaquetado y repositorio:** Se agregó `.gitignore` en `Proyecto Aerolinea\` excluyendo `bin/`, `obj/`, `.vs/`, `packages/` y archivos comprimidos/secretos locales; antes de generar el ZIP final de entrega se deben excluir dichas carpetas de compilación.
- **Páginas internas `Manage/*` de Identity:** Conservan los atributos `[TempData] StatusMessage` propios del scaffolding estándar de Microsoft Identity (`16` coincidencias totales en la auditoría estática) para retroalimentación tras cambio de contraseña o 2FA, mientras todo el código de la aplicación (`Controllers/`, `Views/`, `Models/`, `Login`, `Register`, `ExternalLogin`, `ForgotPassword`) registra `0` usos de `TempData`, `ViewData` y `ViewBag`.
