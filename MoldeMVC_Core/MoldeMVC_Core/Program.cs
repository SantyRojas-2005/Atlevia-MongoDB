using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);

// Base de datos SQL Server exclusiva para ASP.NET Core Identity
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));

// Base de datos MongoDB para entidades operacionales (sin capa clásica de persistencia)
builder.Services.Configure<MongoDbSettings>(builder.Configuration.GetSection("MongoDb"));
builder.Services.AddSingleton<IMongoClient>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
    return new MongoClient(settings.ConnectionString);
});
builder.Services.AddSingleton<IMongoDatabase>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
    var client = sp.GetRequiredService<IMongoClient>();
    return client.GetDatabase(settings.DatabaseName);
});
builder.Services.AddSingleton<AerolineaMongoContext>();

// ASP.NET Core Identity con política segura de contraseñas y soporte de Roles
builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;

    options.SignIn.RequireConfirmedAccount = false;
    options.User.RequireUniqueEmail = true;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
})
.AddRoles<IdentityRole>()
.AddErrorDescriber<IdentityErrorDescriberEs>()   // errores de Identity en español
.AddEntityFrameworkStores<ApplicationDbContext>();

// Políticas de autorización por roles funcionales y permisos CRUD
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SoloSuperUsuario", policy =>
        policy.RequireRole(RolesUsuarios.RolSuperUsuario));

    options.AddPolicy("SoloAdministrativos", policy =>
        policy.RequireRole(RolesUsuarios.RolSuperUsuario, RolesUsuarios.RolAdministrador));

    options.AddPolicy("AccesoCounter", policy =>
        policy.RequireRole(RolesUsuarios.RolSuperUsuario, RolesUsuarios.RolAdministrador, RolesUsuarios.RolCounter));

    options.AddPolicy("PermisoView", policy =>
        policy.RequireAssertion(ctx =>
            ctx.User.IsInRole(RolesUsuarios.RolSuperUsuario) ||
            ctx.User.HasClaim(RolesUsuarios.TipoClaimPermiso, RolesUsuarios.PermisoView)));

    options.AddPolicy("PermisoCreate", policy =>
        policy.RequireAssertion(ctx =>
            ctx.User.IsInRole(RolesUsuarios.RolSuperUsuario) ||
            ctx.User.HasClaim(RolesUsuarios.TipoClaimPermiso, RolesUsuarios.PermisoCreate)));

    options.AddPolicy("PermisoEdit", policy =>
        policy.RequireAssertion(ctx =>
            ctx.User.IsInRole(RolesUsuarios.RolSuperUsuario) ||
            ctx.User.HasClaim(RolesUsuarios.TipoClaimPermiso, RolesUsuarios.PermisoEdit)));

    options.AddPolicy("PermisoDelete", policy =>
        policy.RequireAssertion(ctx =>
            ctx.User.IsInRole(RolesUsuarios.RolSuperUsuario) ||
            ctx.User.HasClaim(RolesUsuarios.TipoClaimPermiso, RolesUsuarios.PermisoDelete)));
});

// Login federado: Microsoft (siempre habilitado) y Google (opcional).
// Las credenciales se leen de appsettings.json, User Secrets o variables de entorno.
var microsoftClientId = builder.Configuration["MicrosoftClientId"];
var microsoftClientSecret = builder.Configuration["MicrosoftClientSecret"]
    ?? builder.Configuration["MicrosoftSecretId"];

var googleClientId = builder.Configuration["GoogleClientId"];
var googleClientSecret = builder.Configuration["GoogleClientSecret"];
// Google solo se habilita cuando ambas claves están configuradas (si no, el botón no aparece)
var googleConfigurado =
    !string.IsNullOrWhiteSpace(googleClientId) && !googleClientId.StartsWith("CONFIGURAR", StringComparison.OrdinalIgnoreCase) &&
    !string.IsNullOrWhiteSpace(googleClientSecret) && !googleClientSecret.StartsWith("CONFIGURAR", StringComparison.OrdinalIgnoreCase);

var autenticacion = builder.Services.AddAuthentication();

autenticacion.AddMicrosoftAccount(opciones =>
{
    opciones.ClientId = string.IsNullOrWhiteSpace(microsoftClientId)
        ? "CONFIGURAR_MICROSOFT_CLIENT_ID_EN_USER_SECRETS_O_ENV"
        : microsoftClientId;
    opciones.ClientSecret = string.IsNullOrWhiteSpace(microsoftClientSecret)
        ? "CONFIGURAR_MICROSOFT_CLIENT_SECRET_EN_USER_SECRETS_O_ENV"
        : microsoftClientSecret;
});

if (googleConfigurado)
{
    autenticacion.AddGoogle(opciones =>
    {
        opciones.ClientId = googleClientId!;
        opciones.ClientSecret = googleClientSecret!;
    });
}

builder.Services.PostConfigure<CookieAuthenticationOptions>(
    IdentityConstants.ApplicationScheme,
    opciones =>
    {
        opciones.LoginPath = "/Identity/Account/Login";
        opciones.AccessDeniedPath = "/Identity/Account/AccessDenied";
        opciones.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        opciones.SlidingExpiration = true;
    });

builder.Services.AddHttpContextAccessor();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// Mensajes del framework (validación, conversión de valores) en español: ver Data/MensajesEnEspanol.cs
builder.Services.AddControllersWithViews(options => MensajesEnEspanol.ConfigurarMvc(options));

var app = builder.Build();

// La aplicación NO crea ni migra bases de datos al iniciar: SQL Server (AerolineaCore_Identity) y
// MongoDB (AerolineaVIP_MongoBD) deben existir previamente (scripts de la carpeta database o la BD que se utilice).
// Lo único que se verifica al iniciar es que existan los roles funcionales, sus permisos y los usuarios semilla de Identity.
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        await RolesUsuarios.InitializeRolesAsync(services);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "No se pudieron inicializar los roles de Identity (¿existe la base AerolineaCore_Identity con sus tablas?).");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

await app.RunAsync();
