# ALTÉVIA · Aerolínea VIP — Sistema Web (ASP.NET Core 9 MVC)

Sistema web monolítico para buscar vuelos, reservar asientos, pagar (simulado), hacer check-in y administrar la operación de una aerolínea VIP con flota Embraer Phenom 300E.

Usa **dos bases de datos**:

| Motor | Base | Contenido |
| :--- | :--- | :--- |
| SQL Server | `AerolineaCore_Identity` | Usuarios, roles, permisos CRUD y logins externos (ASP.NET Core Identity) |
| MongoDB | `AerolineaVIP_MongoBD` | Toda la operación: 11 colecciones (vuelos, rutas, aeronaves, reservas, asignaciones, compras, etc.) |

El detalle técnico completo está en [`INFORME_TECNICO_AEROLINEA_VIP.md`](INFORME_TECNICO_AEROLINEA_VIP.md) (también en PDF).

---

## Requisitos

- .NET SDK 9.0
- SQL Server (instancia local `.`) y SQL Server Management Studio
- MongoDB Community Server y `mongosh`
- Visual Studio 2022 (17.13 o superior, por el formato `.slnx`) o `dotnet` CLI

## Estructura

```text
Proyecto Aerolinea/
├── README.md
├── INFORME_TECNICO_AEROLINEA_VIP.md / .pdf
├── database/
│   ├── AerolineaCore_Identity.sql                (base SQL Server de Identity)
│   ├── 01_Estructura_AerolineaVIP_Mongo.js       (colecciones, validaciones e índices)
│   ├── 02_Datos_AerolineaVIP_Mongo.js            (datos semilla + 14 días de vuelos futuros)
│   └── 03_Vuelos_Proximos_AerolineaVIP_Mongo.js  (agrega vuelos faltantes de los próximos 30 días)
└── MoldeMVC_Core/
    ├── MoldeMVC_Core.slnx
    └── MoldeMVC_Core/   (Controllers, Models con clases _PARTIAL, Views, Data, Roles, Areas/Identity)
```

## Instalación

La aplicación **no crea ni migra las bases de datos al iniciar**: hay que crearlas antes con los scripts.

1. **SQL Server:** abrir `database/AerolineaCore_Identity.sql` en SSMS y ejecutarlo.
2. **MongoDB:** desde la carpeta `database/`:
   ```bash
   mongosh --file 01_Estructura_AerolineaVIP_Mongo.js
   mongosh --file 02_Datos_AerolineaVIP_Mongo.js
   ```
   Si después de unos días ya no hay vuelos futuros para probar, ejecutar (no borra nada):
   ```bash
   mongosh --file 03_Vuelos_Proximos_AerolineaVIP_Mongo.js
   ```
3. **Cadenas de conexión:** revisar `appsettings.json` (`ConnectionStrings:DefaultConnection` y `MongoDb`). Por defecto usan `Server=.` con usuario `sa` y `mongodb://localhost:27017`.
4. **Ejecutar** con el perfil **https**:
   ```bash
   cd MoldeMVC_Core/MoldeMVC_Core
   dotnet run --launch-profile https
   ```
   La aplicación queda en `https://localhost:7179`. Al iniciar crea o verifica los roles, los permisos y los usuarios semilla.

## Usuarios de prueba

| Rol | Usuario | Contraseña |
| :--- | :--- | :--- |
| SuperUsuario | `superusuario` | `SuperVip#2026` |
| Administrador | `administrador` | `AdminVip#2026` |
| Counter | `counter01` | `CounterVip#2026` |
| Cliente | `cliente01` | `ClienteVip#2026` |
| Cliente con reservas semilla | `mariana.cevallos`, `carlos.andrade`, `diego.zambrano`, `gabriela.herrera`, `luis.mendoza` | `ClienteVip#2026` |

Se puede ingresar con el nombre de usuario o con el correo.

## Login federado (Microsoft y Google)

En la pantalla de inicio de sesión aparece un botón por cada proveedor configurado. Las cuentas nuevas se crean automáticamente con rol **Cliente**, y se guardan el nombre y el apellido que entrega el proveedor.

| Proveedor | Claves | URI de redirección a registrar |
| :--- | :--- | :--- |
| Microsoft | `MicrosoftClientId`, `MicrosoftClientSecret` | `https://localhost:7179/signin-microsoft` |
| Google | `GoogleClientId`, `GoogleClientSecret` | `https://localhost:7179/signin-google` |

- **Microsoft:** Azure Portal → *Registros de aplicaciones* → nueva aplicación. En tipo de cuenta, elegir «cualquier directorio organizativo y cuentas personales de Microsoft». Crear un secreto en *Certificados y secretos*.
- **Google:** Google Cloud Console → *APIs y servicios* → *Credenciales* → *ID de cliente OAuth* (aplicación web). Mientras la pantalla de consentimiento esté en modo «Prueba», agregar como usuarios de prueba los correos que vayan a ingresar.
- El botón de Google solo aparece si sus dos claves están configuradas. El de Microsoft siempre aparece, pero no funciona hasta cargar las claves reales.

Las credenciales se cargan con **User Secrets**, para que no queden en el código ni en el repositorio:

```bash
cd MoldeMVC_Core/MoldeMVC_Core
dotnet user-secrets set "MicrosoftClientId" "<client-id-de-azure>"
dotnet user-secrets set "MicrosoftClientSecret" "<secreto-de-azure>"
dotnet user-secrets set "GoogleClientId" "<client-id>.apps.googleusercontent.com"
dotnet user-secrets set "GoogleClientSecret" "<secreto-de-google>"
```

> Si se ejecuta con el perfil `http` (puerto 5109), el login externo falla con «Correlation failed». Usar siempre `https`.

## Datos útiles para probar

- **Pago simulado:** cualquier tarjeta válida se aprueba; una tarjeta terminada en `0000` se rechaza.
- **Reservas sin pago:** quedan `PENDIENTE` por 2 horas y luego expiran y liberan el asiento.
- **Check-in:** habilitado desde 48 horas hasta 2 horas antes de la salida, solo para reservas pagadas.
- **Cancelación:** el cliente puede cancelar hasta 24 horas antes de la salida. No se puede cancelar si el vuelo ya salió o si un pasajero ya hizo check-in. Si la reserva estaba pagada, se emite una Nota de Crédito con 20% de penalización.
- **Galápagos (GPS):** solo se vende como itinerario `UIO ↔ GPS` con escala de 1 hora en Guayaquil, con la misma aeronave y el mismo asiento en ambos tramos.

## Arquitectura en breve

- Patrón MVC **sin ViewModels**: las vistas usan directamente las entidades de `Models/`, y cada entidad tiene su archivo `<Entidad>_PARTIAL.cs` con DataAnnotations, propiedades de pantalla y cálculos del dominio.
- No se usan `ViewBag`, `ViewData` ni `TempData` en el código de la aplicación. Los mensajes viajan como parámetros (`mensajeExito`, `mensajeError`).
- Acceso directo a MongoDB mediante `Data/AerolineaMongoContext.cs`, sin capa de repositorios.
- Roles: `SuperUsuario`, `Administrador`, `Counter`, `Cliente`. Los permisos CRUD (`View`, `Create`, `Edit`, `Delete`) son claims de rol administrables desde *Gestión de Usuarios y Permisos*.
- Todo el código de controladores es asíncrono (`async`/`await`).

## Entrega

Antes de comprimir el proyecto:
- Excluir `bin/`, `obj/` y `.vs/` (ya están en `.gitignore`).
- Dejar placeholders en `MicrosoftClientId`, `MicrosoftClientSecret`, `GoogleClientId` y `GoogleClientSecret` dentro de `appsettings.json`.
