using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using MVSystemApi.Handlers;
using MVSystemApi.Interfaz;
using MVSystemApi.Model;
using MVSystemApi.Model_Negocio;
using MVSystemApi.Model_Negocio.Seguridad;
using MVSystemApi.ModelsEF;
using MVSystemApi.MonitorSync;
using MVSystemApi.Services;
using Rotativa.AspNetCore;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Rendimiento (Tarea 4.1): minimo de hilos del pool. El acceso a datos es sincrono (cada consulta ocupa un hilo)
// y con el minimo por defecto (= nucleos, 1 en el plan actual) el pool agrega solo ~1 hilo cada 0.5 s: el Dashboard
// lanza ~6 consultas a la vez y las peticiones hacen cola. 30 = limite de trabajadores concurrentes de Azure SQL Basic.
// Configurable sin recompilar: Rendimiento:MinHilosTrabajo / Rendimiento:MinHilosES (no es un tope, el pool puede crecer mas).
{
    ThreadPool.GetMinThreads(out var minTrabajoActual, out var minEsActual);
    ThreadPool.GetMaxThreads(out var maxTrabajo, out var maxEs);
    var minTrabajo = Math.Min(Math.Max(builder.Configuration.GetValue("Rendimiento:MinHilosTrabajo", 30), minTrabajoActual), maxTrabajo);
    var minEs = Math.Min(Math.Max(builder.Configuration.GetValue("Rendimiento:MinHilosES", 30), minEsActual), maxEs);
    ThreadPool.SetMinThreads(minTrabajo, minEs);
}

// Fallos de sincronizacion con la base espejo ([SYNC-FALLO]) a un archivo permanente (LogFiles\sync-fallos-AAAAMM.log)
builder.Logging.AddProvider(new SyncFallosLoggerProvider(builder.Environment.ContentRootPath));

// Sin secretos en el repositorio: se leen de la configuracion (variables del App Service o user-secrets).
// Si faltan los indispensables, el API no arranca y lo dice en el log.
{
    var faltantes = new List<string>();
    var llaveJwt = builder.Configuration["Jwt:Key"];
    if (string.IsNullOrWhiteSpace(llaveJwt) || llaveJwt.Length < 32)
        faltantes.Add("Jwt__Key (minimo 32 caracteres)");
    if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("MVSystemSeguridad")))
        faltantes.Add("ConnectionStrings__MVSystemSeguridad");
    if (faltantes.Count > 0)
        throw new InvalidOperationException("Configuracion incompleta. Defina estas variables: " + string.Join(", ", faltantes));
}


builder.Services.AddControllers().AddNewtonsoftJson(x => {
    x.SerializerSettings.ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Ignore;
    x.SerializerSettings.ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver();
});
builder.Services.AddControllersWithViews().AddNewtonsoftJson(x => {
    x.SerializerSettings.ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Ignore;
    x.SerializerSettings.ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver();
}).AddRazorRuntimeCompilation();
builder.Services.AddMvc(opt => opt.EnableActionInvokers = false);
builder.Services.AddCors();
builder.Services.AddDbContext<SEGURIDADContext>(opt => opt.UseSqlServer(builder.Configuration.GetConnectionString(@"MVSystemSeguridad")));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHttpClient<WhatsAppService>();

// Configurar HttpClientFactory para FacEDGIService con X-Api-Key header
builder.Services.AddHttpClient("FacEDGI")
    .ConfigureHttpClient((client) =>
    {
        var config = builder.Configuration;
        client.BaseAddress = new Uri(config["FacEDGI:BaseUrl"] ?? "https://api.easyconexion.com/ecf-rd");
        client.Timeout = TimeSpan.FromSeconds(int.Parse(config["FacEDGI:Timeout"] ?? "30"));
        client.DefaultRequestHeaders.Add("X-Api-Key", config["FacEDGI:ApiKey"]);
    });

builder.Services.AddScoped<IFacEDGIService, FacEDGIService>();
builder.Services.AddSingleton<WhatsAppService>();

builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Api MvSystem REST",
        Version = "v1"
    });
});

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<SesionUsuarioValidador>();
builder.Services.AddSingleton<LimiteIntentosLogin>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(jwtBearerOptions =>
{
    jwtBearerOptions.TokenValidationParameters = new TokenValidationParameters()
    {
        ValidateLifetime = true,
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Issuer"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"])),
        ClockSkew = TimeSpan.Zero,
    };

    // Corte inmediato: usuario desactivado, o token emitido antes de Usuarios.TokensValidosDesde (desconectar)
    jwtBearerOptions.Events = new JwtBearerEvents
    {
        OnTokenValidated = async contexto =>
        {
            var principal = contexto.Principal;
            var codigoTexto = principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                              ?? principal?.FindFirst("nameid")?.Value;
            if (!int.TryParse(codigoTexto, out var codigo))
            {
                contexto.Fail("Token sin usuario");
                return;
            }

            DateTime? emitidoUtc = null;
            if (long.TryParse(principal?.FindFirst("iat")?.Value, out var iat))
                emitidoUtc = DateTimeOffset.FromUnixTimeSeconds(iat).UtcDateTime;

            var validador = contexto.HttpContext.RequestServices.GetRequiredService<SesionUsuarioValidador>();
            if (!await validador.EsValidaAsync(codigo, emitidoUtc))
            {
                contexto.Response.Headers["X-Sesion-Cerrada"] = "1";
                contexto.Fail("Sesión cerrada por el administrador");
            }
        }
    };
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuthorizationHandler, RolesAuthorizationHandler>();
builder.Services.AddScoped<IRoleService, RoleService>();

// Configurar opciones de Facturaci�n
builder.Services.Configure<FacturacionSettings>(builder.Configuration.GetSection("Facturacion"));

// Monitor de sincronizacion principal/espejo con alertas (apagado por defecto: Monitor:Habilitado)
builder.Services.Configure<MonitorOptions>(builder.Configuration.GetSection("Monitor"));
builder.Services.AddSingleton<RevisorSincronizacion>();
builder.Services.AddSingleton<EstadoAlertas>();
builder.Services.AddSingleton<NotificadorAlertas>();
builder.Services.AddHostedService<MonitorSincronizacionService>();
builder.Services.AddSingleton<SeguimientoComprobantes>();
builder.Services.AddSingleton<Proveedor2Lector>();
builder.Services.AddHostedService<SeguimientoComprobantesService>();

#region CONFIGURE SERVICES
//(_ => new AccesoDatos(builder.Configuration.GetConnectionString("MVSystem")));
builder.Services.AddTransient<IAccesoDatos, AccesoDatos>();
builder.Services.AddTransient<AccesoDatos>();
builder.Services.AddTransient<ISyncService, SyncService>();
builder.Services.AddSingleton<UsoSistemaService>();
builder.Services.AddSingleton<AvisosService>();
builder.Services.AddScoped<Catalogos_Negocio>();
builder.Services.AddScoped<Clientes_Negocio>();
builder.Services.AddScoped<Vendedores_Negocio>();
builder.Services.AddScoped<Proveedores_Negocio>();
builder.Services.AddScoped<Accesorios_Negocio>();
builder.Services.AddScoped<Equipos_Negocio>();
builder.Services.AddScoped<Facturas_Negocio>();
builder.Services.AddScoped<Cotizacion_Negocio>();
builder.Services.AddScoped<Marcas_Negocio>();
builder.Services.AddScoped<Utilidades_Negocio>();
builder.Services.AddScoped<SeguridadService>();
builder.Services.AddScoped<JwtService>();
builder.Services.AddScoped<PreFacturas_Negocio>();
builder.Services.AddScoped<Inventario_Negocio>();

// Servicios de Facturaci�n Electr�nica (DGI)
builder.Services.AddScoped<IFacEDGIService, FacEDGIService>();

// Servicios de Seguridad
builder.Services.AddScoped<UsuariosService>();
builder.Services.AddScoped<PermisosService>();
builder.Services.AddScoped<RolesService>();  // RolesService hereda de PerfilesService
builder.Services.AddScoped<AsignacionesService>();
builder.Services.AddScoped<ITracking, Tracking_Negocio>();
builder.Services.AddScoped<DepartamentosService>();
builder.Services.AddScoped<ModulosService>();
builder.Services.AddScoped<SistemasService>();

#endregion

var app = builder.Build();

// Opcionales segun la empresa: solo se avisa (la facturacion electronica del proveedor afectado no funcionaria)
foreach (var (clave, variable) in new[] { ("ConnectionStrings:Proveedor2MicroStar", "ConnectionStrings__Proveedor2MicroStar"), ("FacEDGI:ApiKey", "FacEDGI__ApiKey") })
    if (string.IsNullOrWhiteSpace(builder.Configuration[clave]))
        app.Logger.LogWarning("[Config] Falta {Variable}: la facturacion electronica de ese proveedor no funcionara.", variable);

var whatsappService = app.Services.GetRequiredService<WhatsAppService>();
var autoStart = builder.Configuration.GetValue<bool>("WhatsApp:AutoStart");

// Desactivar servicio WhatsApp al iniciar la API
autoStart = false;

if (autoStart)
{
    _ = Task.Run(async () =>
    {
        await Task.Delay(3000);
        await whatsappService.IniciarServidorWhatsApp();
    });
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Api MvSystem REST");
        c.RoutePrefix = string.Empty;
    });
}
else
{
    // Errores no controlados: se registran completos con una referencia y el cliente solo recibe un mensaje generico
    app.UseExceptionHandler(errorApp => errorApp.Run(async contexto =>
    {
        var id = ErroresApi.NuevoId();
        var excepcion = contexto.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
        ErroresApi.Registrar(excepcion, id);
        contexto.Response.StatusCode = StatusCodes.Status500InternalServerError;
        contexto.Response.ContentType = "application/json";
        await contexto.Response.WriteAsJsonAsync(new { error = ErroresApi.MensajeGenerico, id });
    }));
}

ErroresApi.Inicializar(app.Services.GetRequiredService<ILoggerFactory>());

app.UseStaticFiles();
app.UseRouting();
// CORS: solo los dominios de Cors:Origenes. En Development tambien localhost. Si la lista esta vacia (o trae "*") se mantiene
// el comportamiento anterior (cualquier origen) y se avisa en el log, para no romper el front al publicar sin configurarla.
var origenesCors = (builder.Configuration.GetSection("Cors:Origenes").Get<string[]>() ?? Array.Empty<string>())
    .Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim().TrimEnd('/')).ToArray();
var cualquierOrigen = origenesCors.Length == 0 || origenesCors.Contains("*");
if (cualquierOrigen)
    app.Logger.LogWarning("[CORS] Cors:Origenes esta vacio: se acepta cualquier origen. Configure los dominios del front.");
app.UseCors(politica =>
{
    politica.WithMethods("GET", "POST", "PUT", "DELETE").AllowAnyHeader().WithExposedHeaders("X-Sesion-Cerrada");
    if (cualquierOrigen)
        politica.WithOrigins("*");
    else if (app.Environment.IsDevelopment())
        politica.SetIsOriginAllowed(origen => origenesCors.Contains(origen.TrimEnd('/'), StringComparer.OrdinalIgnoreCase) || new Uri(origen).IsLoopback);
    else
        politica.WithOrigins(origenesCors);
});

app.UseAuthentication();
app.UseAuthorization();

app.UseHttpsRedirection();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Films}/{action=Index}/{id?}").RequireAuthorization();

app.UseEndpoints(endpoints =>
{
    endpoints.MapControllers().RequireAuthorization();
});

#pragma warning disable CS0618
RotativaConfiguration.Setup((Microsoft.AspNetCore.Hosting.IHostingEnvironment)app.Environment);
#pragma warning restore CS0618

app.Run();
