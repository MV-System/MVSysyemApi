using DTO;
using Microsoft.Extensions.Caching.Memory;
using MVSystemApi.Interfaz;
using MVSystemApi.Model_Negocio.Seguridad;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using MVSystemApi.MonitorSync;

namespace MVSystemApi.Model
{
    public class AccesoDatos : IAccesoDatos
    {
        private readonly NotificadorAlertas _notificadorAlertas;
        private readonly SqlConnection cn;
        public static int Numero_Registro;
        private readonly string _connectionStrings;
        private readonly IMemoryCache _memoryCache;
        private readonly ILogger<AccesoDatos> _logger;
        private readonly ISyncService _sync;
        private readonly string _seguridadConnectionString;
        private readonly string _proveedor2ConnectionString;
        private readonly string _dgiQrBaseUrl;
        private readonly string _dgiQrBaseUrlFiscal;
        private readonly int _laptopsHorasMaxCustodia;
        private readonly bool _laptopsBloquearVencidos;
        public static Int64 codigo;

        // Propiedad pública para acceder a la cadena de conexión
        public string ConnectionString => _connectionStrings;

        public AccesoDatos(IHttpContextAccessor httpContextAccessor, SeguridadService seguridad, IMemoryCache memoryCache, ILogger<AccesoDatos> logger, ISyncService sync, IConfiguration configuration, NotificadorAlertas notificadorAlertas = null)
        {
            _notificadorAlertas = notificadorAlertas;
            _memoryCache = memoryCache;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _sync = sync;
            _seguridadConnectionString = configuration.GetConnectionString("MVSystemSeguridad") ?? string.Empty;
            _proveedor2ConnectionString = configuration.GetConnectionString("Proveedor2MicroStar") ?? string.Empty;
            _dgiQrBaseUrl = configuration["Dgi:QrBaseUrl"] ?? string.Empty;
            _dgiQrBaseUrlFiscal = configuration["Dgi:QrBaseUrlFiscal"] ?? string.Empty;
            _laptopsHorasMaxCustodia = configuration.GetValue("Laptops:HorasMaxCustodia", 24);
            _laptopsBloquearVencidos = configuration.GetValue("Laptops:BloquearTecnicoConPendientesVencidos", false);
            var keyConnString = $"ConnString:{httpContextAccessor.HttpContext.User.Identity.Name}";

            if (_memoryCache.TryGetValue<string>(keyConnString, out var value))
                _connectionStrings = value;
            else
            {
                var conn = seguridad.GetConnStringByUser(httpContextAccessor.HttpContext.User.Identity.Name);
                _memoryCache.Set(keyConnString, conn, TimeSpan.FromMinutes(13));
                _connectionStrings = conn;
            }

            cn = new SqlConnection(_connectionStrings);
        }
        public DataTable GetCanalesLista(int Id_Canal)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_Canales_Consulta_Combo";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Id_Canal", Id_Canal);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public List<ReparacionReporteDTO> ObtenerReparaciones(ReparacionReporteFiltro filtro)
        {
            try
            {
                var lista = new List<ReparacionReporteDTO>();
                using var cn = new SqlConnection(_connectionStrings);
                using var cmd = new SqlCommand("SP_Reparaciones_consulta_facturacion", cn); // Debes tener este SP en tu BD
                cmd.CommandType = CommandType.StoredProcedure;

                // Agrega los par�metros seg�n tu filtro
                cmd.Parameters.AddWithValue("@IdReparacion", filtro.IdReparacion ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@IdCliente", filtro.IdCliente ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@FechaInicio", filtro.FechaInicio ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@FechaFin", filtro.FechaFin ?? (object)DBNull.Value);

                cn.Open();
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    lista.Add(new ReparacionReporteDTO
                    {
                        IdReparacion = reader.GetInt64(reader.GetOrdinal("ID_Reparacion")),
                        Imei = reader["Imei"]?.ToString(),
                        // NombreCliente = reader["NombreCliente"]?.ToString(),
                        // ApellidoCliente = reader["ApellidoCliente"]?.ToString(),
                        Detalle_Reparacion = reader["Detalle_Reparacion"]?.ToString(),
                        Observaciones = reader["Observaciones"]?.ToString(),
                        descripcion = reader["Detalle_Reparacion"]?.ToString(),
                        // Total = reader.GetDecimal(reader.GetOrdinal("Total")),
                        Precio = reader.GetDecimal(reader.GetOrdinal("Precio")),
                        // Fecha_Entrega = reader.GetDateTime(reader.GetOrdinal("Fecha_Entrega")),
                        // Usuario = reader["Usuario"]?.ToString(),
                        // Modelo = reader["Modelo"]?.ToString()
                    });
                }
                return lista;

            }
            catch (Exception)
            {

                throw;
            }

        }
        /// <summary>
        /// Author: Xavier Mejia
        /// Date: 21.FEB.2023
        /// </summary>
        /// <param name="numeroFactura">The receipt number</param>
        /// <param name="sucursal">The sucursal id</param>
        /// <returns>
        /// DataTable
        /// </returns>
        public DataTable GetDetalleCotizacionConsulta(int numeroFactura, int sucursal)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Detalle_Cotizacion_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@numeroFactura", numeroFactura);
                cmd.Parameters.AddWithValue("@sucursal", sucursal);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable GetCotizaciones(CotizacionConsultaFiltro filtro)
        {
            cn.Open();
            try
            {
                using SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Cotizacion_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add("@PageIndex", SqlDbType.Int).Value = filtro.PageIndex;
                cmd.Parameters.Add("@PageSize", SqlDbType.Int).Value = filtro.PageSize;
                cmd.Parameters.Add("@Criterio", SqlDbType.VarChar, 100).Value =
                    string.IsNullOrWhiteSpace(filtro.Criterio) ? DBNull.Value : filtro.Criterio.Trim();
                cmd.Parameters.Add("@Sucursal", SqlDbType.Int).Value = filtro.Sucursal;
                cmd.Parameters.Add("@Vendedor", SqlDbType.Int).Value = filtro.Vendedor;
                cmd.Parameters.Add("@IdTipoPago", SqlDbType.Int).Value = filtro.IdTipoPago;
                cmd.Parameters.Add("@Fecha_Inicio", SqlDbType.Date).Value =
                    string.IsNullOrWhiteSpace(filtro.FechaInicio) ? DBNull.Value : DateTime.Parse(filtro.FechaInicio).Date;
                cmd.Parameters.Add("@Fecha_Final", SqlDbType.Date).Value =
                    string.IsNullOrWhiteSpace(filtro.FechaFinal) ? DBNull.Value : DateTime.Parse(filtro.FechaFinal).Date;
                cmd.Parameters.Add("@Estado", SqlDbType.Char, 1).Value =
                    string.IsNullOrWhiteSpace(filtro.Estado) ? DBNull.Value : filtro.Estado;

                using SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                return dt;
            }
            finally
            {
                if (cn.State == ConnectionState.Open) cn.Close();
            }
        }

        public DataTable GetCotizacionPorCodigo(int codigo)
        {
            cn.Open();
            try
            {
                using SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Cotizacion_Consulta_PorCodigo";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add("@Codigo", SqlDbType.Int).Value = codigo;

                using SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                return dt;
            }
            finally
            {
                if (cn.State == ConnectionState.Open) cn.Close();
            }
        }

        public DataTable GetDetalleCotizacionPorCodigo(int codigo)
        {
            cn.Open();
            try
            {
                using SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Detalle_Cotizacion_Consulta_PorCodigo";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add("@Codigo", SqlDbType.Int).Value = codigo;

                using SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                return dt;
            }
            finally
            {
                if (cn.State == ConnectionState.Open) cn.Close();
            }
        }

        /// <summary>
        /// Author: Xavier Mejia
        /// Date: 21.FEB.2023
        /// </summary>
        /// <param name="telefono">The customer phone number </param>
        /// <returns>
        /// DataTable
        /// </returns>
        public DataTable GetCotizacionFacturaConsulta(string telefono)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Cotizacion_Facturar_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_Telefono", telefono);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public int GuardarCotizacion(CotizacionModel model)
        {
            cn.Open();
            SqlTransaction tran = cn.BeginTransaction();
            try
            {
                // Insertar cabecera de cotización
                using (SqlCommand cmd = new SqlCommand("Cotizacion_Insert", cn, tran))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    var numeroCotizacionParam = cmd.Parameters.Add("@Numero_factura", SqlDbType.Int);
                    numeroCotizacionParam.Direction = ParameterDirection.InputOutput;
                    numeroCotizacionParam.Value = 0;
                    cmd.Parameters.AddWithValue("@ID_Cliente", model.IdCliente);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Factura", model.IdTipoFactura);
                    cmd.Parameters.AddWithValue("@ID_Vendedor", model.IdVendedor);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Pagos", model.IdTipoPago);
                    // Cotizacion_Insert usa este parámetro como ID_Sucursal para resolver el Literal.
                    cmd.Parameters.AddWithValue("@ID_Almacen", Convert.ToInt32(model.IdSucursal));
                    cmd.Parameters.AddWithValue("@SubTotal", model.SubTotal);
                    cmd.Parameters.AddWithValue("@Descuento", model.Descuento);
                    cmd.Parameters.AddWithValue("@Itbis", model.Itbis);
                    // Las cotizaciones no llevan comprobante: sin valor se guarda 0 (no requerido)
                    cmd.Parameters.AddWithValue("@NFCTipoNumero", string.IsNullOrWhiteSpace(model.NcfTipoNumero) ? "0" : model.NcfTipoNumero.Trim());
                    cmd.Parameters.AddWithValue("@RNC", model.Rnc ?? "");
                    cmd.Parameters.AddWithValue("@Abono", model.Abono);
                    cmd.Parameters.AddWithValue("@Tiempo_Credito", string.IsNullOrEmpty(model.FechaLimitePago) ? (object)DBNull.Value : DateTime.Parse(model.FechaLimitePago));
                    cmd.Parameters.AddWithValue("@Total", model.Total);
                    cmd.Parameters.AddWithValue("@Cantidad_Articulos", model.CantidadArticulos);
                    cmd.Parameters.AddWithValue("@Nota", model.Nota ?? "");
                    cmd.Parameters.AddWithValue("@Estado", "A");
                    cmd.Parameters.AddWithValue("@Usuario", model.Usuario ?? "");
                    cmd.Parameters.AddWithValue("@fecha_registro", DateTime.Now);

                    cmd.ExecuteNonQuery();

                    int numeroCotizacion = numeroCotizacionParam.Value == DBNull.Value
                        ? 0
                        : Convert.ToInt32(numeroCotizacionParam.Value);

                    if (numeroCotizacion == 0)
                    {
                        tran.Rollback();
                        return 0;
                    }

                    foreach (var art in model.Articulos)
                    {
                        using (SqlCommand cmdDet = new SqlCommand("Detalle_Cotizacion_Insert", cn, tran))
                        {
                            cmdDet.CommandType = CommandType.StoredProcedure;
                            cmdDet.Parameters.AddWithValue("@Numero_Factura", numeroCotizacion);
                            cmdDet.Parameters.AddWithValue("@ID_Sucursal", Convert.ToInt32(model.IdSucursal));
                            cmdDet.Parameters.AddWithValue("@ID_Equipo", string.IsNullOrWhiteSpace(art.IdEquipo) ? "0" : art.IdEquipo.Trim());
                            cmdDet.Parameters.AddWithValue("@Descripcion", art.Descripcion ?? "");
                            cmdDet.Parameters.AddWithValue("@ID_Tipo", art.IdTipo);
                            cmdDet.Parameters.AddWithValue("@ID_Garantia", art.IdGarantia);
                            cmdDet.Parameters.AddWithValue("@ID_Tipo_Factura", model.IdTipoFactura);
                            cmdDet.Parameters.AddWithValue("@ID_Vendedor", model.IdVendedor);
                            cmdDet.Parameters.AddWithValue("@SubTotal", art.SubTotal);
                            cmdDet.Parameters.AddWithValue("@cantidad", art.Cantidad);
                            cmdDet.Parameters.AddWithValue("@precio", art.Precio);
                            cmdDet.Parameters.AddWithValue("@Descuento", art.Descuento);
                            cmdDet.Parameters.AddWithValue("@Itbis", art.Itbis);
                            cmdDet.Parameters.AddWithValue("@Total", art.Total);
                            cmdDet.Parameters.AddWithValue("@Estado", "A");
                            cmdDet.Parameters.AddWithValue("@Usuario", model.Usuario ?? "");
                            cmdDet.Parameters.AddWithValue("@fecha_registro", DateTime.Now);
                            cmdDet.ExecuteNonQuery();
                        }
                    }

                    tran.Commit();
                    _logger.LogInformation("[GuardarCotizacion] Cotización #{Num} guardada con {Art} artículos", numeroCotizacion, model.Articulos.Count);
                    return numeroCotizacion;
                }
            }
            catch (Exception ex)
            {
                tran.Rollback();
                _logger.LogError(ex, "[GuardarCotizacion] Error al guardar cotización");
                throw;
            }
            finally
            {
                if (cn.State == ConnectionState.Open) cn.Close();
            }
        }

        /// <summary>
        /// Author: Xavier Mejia
        /// Date: 26.ENE.2023
        /// </summary>
        /// <returns>
        /// DataTable
        /// </returns>
        public DataTable GetFacturaNumeroUltimo()
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Facturas_Consulta_ultimo";
                cmd.CommandType = CommandType.StoredProcedure;

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        /// <summary>
        /// Author: Xavier Mejia
        /// Date: 8.Oct.2022
        /// </summary>
        /// <param name="numeroFactura">The receipt number</param>
        /// <param name="sucursal">The sucursal id</param>
        /// <returns>
        /// DataTable
        /// </returns>
        public DataTable GetDetalleFacturaConsulta(int numeroFactura, int? sucursal)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Detalle_Factura_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@numeroFactura", numeroFactura);
                cmd.Parameters.AddWithValue("@sucursal", sucursal ?? 1);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        /// <summary>
        /// Author: Xavier Mejia
        /// Date: 8.Oct.2022
        /// </summary>
        /// <param name="consulta">The factura model</param>
        /// <returns>
        /// DataTable
        /// </returns>
        public DataTable GetFacturas(FacturaFilter consulta)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_Facturas_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Almacen", consulta.Almacen);
                cmd.Parameters.AddWithValue("@Vendedor", consulta.IdVendedor);
                cmd.Parameters.AddWithValue("@Comprobante", consulta.ComprobanteCheck);
                cmd.Parameters.AddWithValue("@Criterio", consulta.Criterio);
                cmd.Parameters.AddWithValue("@Fecha_Inicio", consulta.FechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", consulta.FechaFinal);
                cmd.Parameters.AddWithValue("@PageIndex", consulta.PageIndex);
                cmd.Parameters.AddWithValue("@PageSize", consulta.PageSize);
                cmd.Parameters.AddWithValue("@EstadoFactura", consulta.EstadoFactura);
                cmd.Parameters.Add("@IdTipoPago", SqlDbType.Int).Value = consulta.IdTipoPago;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable GetFacturasReporte(FacturaFilter consulta, string estado = "A")
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_Facturas_Consulta_reporte";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Almacen", consulta.Almacen);
                cmd.Parameters.AddWithValue("@Vendedor", consulta.IdVendedor);
                cmd.Parameters.AddWithValue("@Numero_factura", consulta.NumeroFactura);
                cmd.Parameters.AddWithValue("@Fecha_Inicio", consulta.FechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", consulta.FechaFinal);
                // Solo se envía para facturas anuladas ('X'); el caso normal no depende del parámetro nuevo del SP
                if (!string.IsNullOrEmpty(estado) && estado != "A")
                {
                    cmd.Parameters.AddWithValue("@Estado", estado);
                }
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        /// <summary>
        /// Motivo, usuario y fecha con que se anuló una factura (null si no está anulada).
        /// Se consulta aparte para no cambiar la salida de los SP de reporte.
        /// </summary>
        public FacturaAnulacionInfo ObtenerAnulacionFactura(int numeroFactura, int idSucursal)
        {
            using var cnAnulacion = new SqlConnection(_connectionStrings);
            using var cmd = new SqlCommand(@"
                SELECT Motivo_Anulacion, Usuario_Anulacion, Fecha_Anulacion
                  FROM dbo.Facturas
                 WHERE Numero_Factura = @Numero_Factura AND ID_Sucursal = @ID_Sucursal AND Estado = 'X'", cnAnulacion);
            cmd.Parameters.AddWithValue("@Numero_Factura", numeroFactura);
            cmd.Parameters.AddWithValue("@ID_Sucursal", idSucursal);

            cnAnulacion.Open();
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;

            return new FacturaAnulacionInfo
            {
                Motivo = reader.IsDBNull(0) ? null : reader.GetString(0),
                Usuario = reader.IsDBNull(1) ? null : reader.GetString(1),
                Fecha = reader.IsDBNull(2) ? (DateTime?)null : reader.GetDateTime(2)
            };
        }

        /// <summary>
        /// Renglones de una factura ANULADA (Detalle_Factura_Consulta solo devuelve los activos).
        /// Se usa para el resumen por modelo de la reimpresión de facturas anuladas.
        /// </summary>
        public List<DetalleFactura> ObtenerDetalleFacturaAnulada(int numeroFactura, int idSucursal)
        {
            var detalles = new List<DetalleFactura>();

            using var cnDetalle = new SqlConnection(_connectionStrings);
            using var cmd = new SqlCommand(@"
                SELECT df.ID_Equipo, df.Numero_Factura, df.Descripcion, df.cantidad, df.precio,
                       df.SubTotal, df.Itbis, df.Descuento, df.Total, df.ID_Tipo
                  FROM dbo.Detalle_Facturas df
                 WHERE df.Numero_Factura = @Numero_Factura
                   AND df.Estado = 'X'
                   AND df.LiteralF = (SELECT TOP 1 f.Literal FROM dbo.Facturas f
                                       WHERE f.Numero_Factura = @Numero_Factura AND f.ID_Sucursal = @ID_Sucursal)
                                     + CONVERT(VARCHAR(10), @Numero_Factura)", cnDetalle);
            cmd.Parameters.AddWithValue("@Numero_Factura", numeroFactura);
            cmd.Parameters.AddWithValue("@ID_Sucursal", idSucursal);

            cnDetalle.Open();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                detalles.Add(new DetalleFactura
                {
                    IdEquipo = Convert.ToString(reader["ID_Equipo"]),
                    NumeroFactura = Convert.ToInt32(reader["Numero_Factura"]),
                    Descripcion = reader["Descripcion"] == DBNull.Value ? "" : Convert.ToString(reader["Descripcion"]),
                    Cantidad = reader["cantidad"] == DBNull.Value ? 0 : Convert.ToInt32(reader["cantidad"]),
                    Precio = reader["precio"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["precio"]),
                    SubTotal = reader["SubTotal"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["SubTotal"]),
                    Itbis = reader["Itbis"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["Itbis"]),
                    Descuento = reader["Descuento"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["Descuento"]),
                    Total = reader["Total"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["Total"]),
                    IdTipo = Convert.ToInt32(reader["ID_Tipo"])
                });
            }
            return detalles;
        }

        public DataTable GetCierreCajaReport(FacturaFilter filtro)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = @"
                    ;WITH FacturasVentas AS (
                        SELECT
                            F.ID_Tipo_Pagos,
                            COUNT(DISTINCT F.Numero_Factura) AS CantidadFacturas,
                            SUM(F.SubTotal) AS SubTotal,
                            SUM(F.Descuento) AS Descuento,
                            SUM(F.Itbis) AS Itbis,
                            SUM(F.Total) AS TotalFacturado,
                            SUM(CASE WHEN F.ID_Tipo_Pagos = 2 THEN F.Total - ISNULL(F.Abono, 0) ELSE 0 END) AS SaldoPendiente
                        FROM Facturas F
                        WHERE CAST(F.Fecha_Registro AS DATE) BETWEEN CAST(@Fecha_Inicio AS DATE) AND CAST(@Fecha_Final AS DATE)
                            AND F.ID_Sucursal = @Almacen
                            AND F.Estado = @EstadoFactura
                            AND (@IdVendedor = 0 OR F.ID_Vendedor = @IdVendedor)
                        GROUP BY F.ID_Tipo_Pagos
                    ),
                    AbonosPorTipo AS (
                        SELECT
                            hp.ID_Tipo_Pagos,
                            COUNT(DISTINCT TRY_CONVERT(INT, hp.Numero_factura)) AS CantidadAbonosRecibidos,
                            SUM(ISNULL(TRY_CONVERT(DECIMAL(18, 2), hp.Total_Abono), 0)) AS MontoAbonos
                        FROM Historio_Pagos hp
                        INNER JOIN Facturas fRel
                            ON fRel.ID_Sucursal = hp.Id_Sucursal
                            AND fRel.Numero_Factura = TRY_CONVERT(INT, hp.Numero_factura)
                        WHERE CAST(hp.Fecha_registro AS DATE) BETWEEN CAST(@Fecha_Inicio AS DATE) AND CAST(@Fecha_Final AS DATE)
                            AND hp.Id_Sucursal = @Almacen
                            AND fRel.ID_Tipo_Pagos = 2
                            AND hp.Total_Abono > 0
                        GROUP BY hp.ID_Tipo_Pagos
                    )
                    SELECT
                        ISNULL(fv.ID_Tipo_Pagos, ab.ID_Tipo_Pagos) AS ID_Tipo_Pagos,
                        ISNULL(fv.CantidadFacturas, 0) AS CantidadFacturas,
                        ISNULL(ab.CantidadAbonosRecibidos, 0) AS CantidadAbonosRecibidos,
                        ISNULL(ab.MontoAbonos, 0) AS MontoAbonos,
                        ISNULL(fv.SubTotal, 0) AS SubTotal,
                        ISNULL(fv.Descuento, 0) AS Descuento,
                        ISNULL(fv.Itbis, 0) AS Itbis,
                        ISNULL(fv.TotalFacturado, 0) AS TotalFacturado,
                        CASE
                            WHEN ISNULL(fv.ID_Tipo_Pagos, ab.ID_Tipo_Pagos) = 1
                            THEN ISNULL(fv.TotalFacturado, 0) + ISNULL(ab.MontoAbonos, 0)
                            ELSE 0
                        END AS EfectivoReal,
                        ISNULL(fv.SaldoPendiente, 0) AS SaldoPendiente,
                        0 AS IsAbono
                    FROM FacturasVentas fv
                    FULL OUTER JOIN AbonosPorTipo ab ON fv.ID_Tipo_Pagos = ab.ID_Tipo_Pagos
                    ORDER BY ISNULL(fv.ID_Tipo_Pagos, ab.ID_Tipo_Pagos) DESC";

                cmd.CommandType = CommandType.Text;
                cmd.Parameters.AddWithValue("@Fecha_Inicio", filtro.FechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", filtro.FechaFinal);
                cmd.Parameters.AddWithValue("@Almacen", filtro.Almacen);
                cmd.Parameters.AddWithValue("@EstadoFactura", filtro.EstadoFactura ?? "");
                cmd.Parameters.AddWithValue("@IdVendedor", filtro.IdVendedor);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        /// <summary>Busca un RNC o cédula en el listado de la DGII (SEGURIDAD, tabla RNC_DGII); null si no está.</summary>
        public async Task<RncDgii> ConsultarRncDgii(string rnc)
        {
            await using var connection = new SqlConnection(_seguridadConnectionString);
            await connection.OpenAsync();

            await using var cmd = new SqlCommand("RNC_DGII_Consulta", connection) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.AddWithValue("@RNC", rnc);

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            return new RncDgii
            {
                Rnc = Convert.ToString(reader["RNC"]),
                RazonSocial = Convert.ToString(reader["Razon_Social"]),
                NombreComercial = reader["Nombre_Comercial"] == DBNull.Value ? null : Convert.ToString(reader["Nombre_Comercial"]),
                Estado = Convert.ToString(reader["Estado"])
            };
        }

        /// <summary>
        /// Obtiene los datos ciertos de la factura origen (FT) necesarios para construir una Nota de Crédito
        /// (Proveedor 2), consultando directamente PIVOT_FACTURAS_ENC local (lo que realmente se transmitió a la DGII),
        /// sin depender de la tabla Facturas para lo demás. Las columnas locales SUB_TOTAL/IMPUESTO/TOTAL son numeric(18,0)
        /// y pierden los decimales: por cada monto, si el valor local es igual al de Facturas redondeado a 0 decimales
        /// se usa el de Facturas (con decimales); si no coincide (descuento, otro tratamiento) se conserva el local,
        /// que es lo que se transmitió. Si la factura no está en Facturas se conservan los locales.
        /// </summary>
        public async Task<Facturas> ObtenerFacturaParaNotaCredito(int numeroFactura, int sucursal, string rncEmisor)
        {
            var factura = await LeerFacturaPivotParaNotaCredito(numeroFactura, sucursal, rncEmisor);
            if (factura == null)
                return null;

            var real = await ObtenerFacturaOrigenNotaCredito(numeroFactura, sucursal);
            if (real != null)
            {
                decimal Corregir(decimal local, decimal real2) =>
                    local == Math.Round(real2, 0, MidpointRounding.AwayFromZero) ? Math.Round(real2, 2) : local;

                factura.SubTotal = Corregir(factura.SubTotal, real.SubTotal);
                factura.Itbis = Corregir(factura.Itbis, real.Itbis);
                factura.Total = Corregir(factura.Total, real.Total);
            }
            return factura;
        }

        private async Task<Facturas> LeerFacturaPivotParaNotaCredito(int numeroFactura, int sucursal, string rncEmisor)
        {
            await using var connection = new SqlConnection(_seguridadConnectionString);
            await connection.OpenAsync();

            // La tabla local la comparten todas las empresas: se filtra también por el RNC del emisor
            await using var cmd = new SqlCommand(@"
SELECT TOP (1)
    NUM_CLIENTE, NUM_RNC, SUB_TOTAL, DESCUENTO, IMPUESTO, TOTAL, ENCF, FECHA_FACTURA
FROM PIVOT_FACTURAS_ENC
WHERE NUM_DOCUMENTO = @numeroFactura AND COD_SUCURSAL = @sucursal AND TIPO_DOCUMENTO = 'FT' AND RNC_EMISOR = @rncEmisor
ORDER BY FECHA_REGISTRO DESC", connection);

            cmd.Parameters.AddWithValue("@numeroFactura", numeroFactura.ToString());
            cmd.Parameters.AddWithValue("@sucursal", sucursal);
            cmd.Parameters.AddWithValue("@rncEmisor", rncEmisor ?? "");

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return null;

            int.TryParse(reader.IsDBNull(reader.GetOrdinal("NUM_CLIENTE")) ? "" : reader.GetString(reader.GetOrdinal("NUM_CLIENTE")), out var idCliente);

            return new Facturas
            {
                NumeroFactura = numeroFactura,
                IdCliente = idCliente,
                IdAlmacen = sucursal,
                SubTotal = reader.GetDecimal(reader.GetOrdinal("SUB_TOTAL")),
                Descuento = reader.GetDecimal(reader.GetOrdinal("DESCUENTO")),
                Itbis = reader.GetDecimal(reader.GetOrdinal("IMPUESTO")),
                Total = reader.GetDecimal(reader.GetOrdinal("TOTAL")),
                RNC = reader.IsDBNull(reader.GetOrdinal("NUM_RNC")) ? "" : reader.GetString(reader.GetOrdinal("NUM_RNC")),
                NcfNumero = reader.IsDBNull(reader.GetOrdinal("ENCF")) ? "" : reader.GetString(reader.GetOrdinal("ENCF")),
                FechaRegistro = reader.GetDateTime(reader.GetOrdinal("FECHA_FACTURA"))
            };
        }

        /// <summary>
        /// Lee de las tablas de la empresa la factura que va a anular una nota de crédito (proveedor 1): cabecera por
        /// número + sucursal, líneas activas por número + literal y pagos. Null si la factura no existe.
        /// </summary>
        public async Task<FacturaOrigenNotaCredito> ObtenerFacturaOrigenNotaCredito(int numeroFactura, int sucursal)
        {
            await using var connection = new SqlConnection(_connectionStrings);
            await connection.OpenAsync();

            FacturaOrigenNotaCredito origen;
            await using (var cmd = new SqlCommand(@"
SELECT TOP (1) Literal, Estado, NCF_NUMERO, NFCTipoNumero, ID_Cliente, SubTotal, Descuento, Itbis, Total, RNC,
       Fecha_Registro, ID_Tipo_Pagos, Tiempo_Credito
  FROM Facturas
 WHERE Numero_Factura = @numero AND ID_Sucursal = @sucursal
 ORDER BY Codigo DESC", connection))
            {
                cmd.Parameters.AddWithValue("@numero", numeroFactura);
                cmd.Parameters.AddWithValue("@sucursal", sucursal);

                await using var reader = await cmd.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return null;

                string Texto(string col) => reader.IsDBNull(reader.GetOrdinal(col)) ? "" : Convert.ToString(reader[col]).Trim();

                origen = new FacturaOrigenNotaCredito
                {
                    NumeroFactura = numeroFactura,
                    Sucursal = sucursal,
                    Literal = Texto("Literal"),
                    Estado = Texto("Estado"),
                    NcfNumero = Texto("NCF_NUMERO"),
                    NcfTipoNumero = int.TryParse(Texto("NFCTipoNumero"), out var tipo) ? tipo : 0,
                    IdCliente = reader.IsDBNull(reader.GetOrdinal("ID_Cliente")) ? 0 : Convert.ToInt32(reader["ID_Cliente"]),
                    SubTotal = Convert.ToDecimal(reader["SubTotal"]),
                    Descuento = Convert.ToDecimal(reader["Descuento"]),
                    Itbis = Convert.ToDecimal(reader["Itbis"]),
                    Total = Convert.ToDecimal(reader["Total"]),
                    RNC = Texto("RNC"),
                    FechaRegistro = Convert.ToDateTime(reader["Fecha_Registro"]),
                    IdTipoPago = reader.IsDBNull(reader.GetOrdinal("ID_Tipo_Pagos")) ? 0 : Convert.ToInt32(reader["ID_Tipo_Pagos"]),
                    TiempoCredito = reader.IsDBNull(reader.GetOrdinal("Tiempo_Credito")) ? (DateTime?)null : Convert.ToDateTime(reader["Tiempo_Credito"]),
                };
            }

            // Líneas activas de ESTA factura (número + literal), con el precio en decimal
            await using (var cmd = new SqlCommand(@"
SELECT ID_Equipo, Descripcion, ID_Tipo, cantidad, precio, SubTotal, Descuento, Itbis, Total
  FROM Detalle_Facturas
 WHERE Numero_Factura = @numero AND LiteralF = @literalF AND Estado = 'A'", connection))
            {
                cmd.Parameters.AddWithValue("@numero", numeroFactura);
                cmd.Parameters.AddWithValue("@literalF", origen.Literal + numeroFactura.ToString());

                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    origen.Detalles.Add(new DetalleFactura
                    {
                        NumeroFactura = numeroFactura,
                        IdEquipo = Convert.ToString(reader["ID_Equipo"]),
                        Descripcion = Convert.ToString(reader["Descripcion"]),
                        IdTipo = Convert.ToInt32(reader["ID_Tipo"]),
                        Cantidad = Convert.ToInt32(reader["cantidad"]),
                        Precio = Convert.ToDecimal(reader["precio"]),
                        SubTotal = Convert.ToDecimal(reader["SubTotal"]),
                        Descuento = Convert.ToDecimal(reader["Descuento"]),
                        Itbis = Convert.ToDecimal(reader["Itbis"]),
                        Total = Convert.ToDecimal(reader["Total"]),
                    });
                }
            }

            foreach (var pago in GetDetallesPagoFactura(numeroFactura, "F"))
            {
                origen.Pagos.Add(new DetallesPagos_Factura
                {
                    Numero_Factura = numeroFactura,
                    ID_Tipo_Pago = pago.ID_Tipo_Pago,
                    Monto_Pago = pago.Monto_Pago,
                    Numero_Referencia = pago.Numero_Referencia,
                });
            }

            return origen;
        }

        /// <summary>Literal real de la factura (Facturas.Literal) por número + sucursal; vacío si no existe.</summary>
        public async Task<string> ObtenerLiteralFactura(int numeroFactura, int sucursal)
        {
            await using var connection = new SqlConnection(_connectionStrings);
            await connection.OpenAsync();
            await using var cmd = new SqlCommand(
                "SELECT TOP (1) Literal FROM Facturas WHERE Numero_Factura = @numero AND ID_Sucursal = @sucursal ORDER BY Codigo DESC", connection);
            cmd.Parameters.AddWithValue("@numero", numeroFactura);
            cmd.Parameters.AddWithValue("@sucursal", sucursal);
            var literal = await cmd.ExecuteScalarAsync();
            return literal == null || literal == DBNull.Value ? "" : Convert.ToString(literal).Trim();
        }

        /// <summary>
        /// Anula la factura por una nota de crédito aprobada. Solo si sigue activa: Proc_Anular_Factura no mira el estado de las
        /// líneas y anular dos veces devolvería el inventario dos veces. Si ya estaba anulada devuelve (true, null) sin tocarla.
        /// </summary>
        public async Task<(bool Anulada, string Error)> AnularFacturaPorNotaCreditoAsync(int numeroFactura, int sucursal, string usuario, string ncfNotaCredito, string motivo = null)
        {
            string estado;
            await using (var connection = new SqlConnection(_connectionStrings))
            {
                await connection.OpenAsync();
                await using var cmd = new SqlCommand(
                    "SELECT TOP (1) Estado FROM Facturas WHERE Numero_Factura = @numero AND ID_Sucursal = @sucursal ORDER BY Codigo DESC", connection);
                cmd.Parameters.AddWithValue("@numero", numeroFactura);
                cmd.Parameters.AddWithValue("@sucursal", sucursal);
                var valor = await cmd.ExecuteScalarAsync();
                estado = valor == null || valor == DBNull.Value ? null : Convert.ToString(valor).Trim();
            }

            if (estado == null)
                return (false, "Factura no encontrada.");
            if (!string.Equals(estado, "A", StringComparison.OrdinalIgnoreCase))
                return (true, null);   // ya estaba anulada

            try
            {
                PostAnulaFactura(new FilterAnulaFactura
                {
                    NumeroFactura = numeroFactura,
                    IDsucursal = sucursal.ToString(),
                    Usuario = usuario,
                    Motivo = motivo ?? $"Anulada por Nota de Crédito {ncfNotaCredito}",
                });
                return (true, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[NC-ANULA-FALLO] La nota de crédito {Ncf} quedó aprobada pero no se pudo anular la factura {Factura} (sucursal {Sucursal})", ncfNotaCredito, numeroFactura, sucursal);
                return (false, ex.Message);
            }
        }

        /// <summary>Alerta por correo/WhatsApp (misma configuración del monitor). Nunca lanza: no puede afectar la operación.</summary>
        private async Task AlertarComprobanteAsync(string asunto, string cuerpo)
        {
            _logger.LogError("{Asunto}: {Cuerpo}", asunto, cuerpo);
            if (_notificadorAlertas == null) return;
            try
            {
                var corto = cuerpo.Length > 300 ? cuerpo.Substring(0, 300) : cuerpo;
                await _notificadorAlertas.EnviarAsync($"[MVSystem] {asunto}", cuerpo, $"MVSystem - {asunto}: {corto}");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo enviar la alerta '{Asunto}'", asunto);
            }
        }

        /// <summary>
        /// Toma un candado de aplicación (sp_getapplock, dueño Session, sin espera) en una conexión dedicada que queda
        /// abierta hasta liberar el candado. Null si otro proceso ya lo tiene.
        /// </summary>
        public async Task<CandadoAplicacion> TomarCandadoAsync(string recurso)
        {
            var conexion = new SqlConnection(_connectionStrings);
            try
            {
                await conexion.OpenAsync();
                await using var cmd = new SqlCommand("sp_getapplock", conexion) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@Resource", recurso);
                cmd.Parameters.AddWithValue("@LockMode", "Exclusive");
                cmd.Parameters.AddWithValue("@LockOwner", "Session");
                cmd.Parameters.AddWithValue("@LockTimeout", 0);
                var retorno = new SqlParameter("@retorno", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
                cmd.Parameters.Add(retorno);
                await cmd.ExecuteNonQueryAsync();

                if (Convert.ToInt32(retorno.Value) < 0)
                {
                    await conexion.DisposeAsync();
                    return null;
                }
                return new CandadoAplicacion(conexion, recurso);
            }
            catch
            {
                await conexion.DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// Genera y reserva de forma atómica el siguiente e-NCF para el tipo de comprobante indicado
        /// (usado para Notas de Crédito, tipoNcf = 34), sin insertar en la tabla Facturas.
        /// </summary>
        public async Task<string> ObtenerNcfNotaCredito(int tipoNcf)
        {
            await using var connection = new SqlConnection(_connectionStrings);
            await using var cmd = new SqlCommand("Proc_Generar_NCF_NotaCredito", connection)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@Tipo_NCF", tipoNcf);

            await connection.OpenAsync();
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return "";

            return reader.IsDBNull(reader.GetOrdinal("NCF")) ? "" : reader.GetString(reader.GetOrdinal("NCF"));
        }

        /// <summary>
        /// Consulta puntual (sin reintentos) del ESTATUS real de un e-CF en la tabla remota
        /// PIVOT_FACTURAS_ENC de Proveedor 2, normalizado (ej. "ACEPTADO", "RECHAZADO_DGII").
        /// </summary>
        public async Task<string> ObtenerEstatusRemotoProveedor2(string encf, string rncEmisor)
        {
            await using var connection = new SqlConnection(_proveedor2ConnectionString);
            await connection.OpenAsync();

            await using var cmd = new SqlCommand(@"
SELECT TOP (1) ESTATUS
FROM PIVOT_FACTURAS_ENC
WHERE ENCF = @encf AND RNC_EMISOR = @rncEmisor", connection);

            cmd.Parameters.AddWithValue("@encf", encf);
            cmd.Parameters.AddWithValue("@rncEmisor", rncEmisor);

            var result = await cmd.ExecuteScalarAsync();
            return NormalizarEstatus(result?.ToString());
        }

        /// <summary>
        /// Obtiene los datos de una Nota de Crédito ya emitida (PIVOT_FACTURAS_ENC/DET local,
        /// TIPO_DOCUMENTO='NC') para armar el reporte PDF. No consulta la tabla Facturas.
        /// </summary>
        public async Task<NotaCreditoReporteViewModel> ObtenerNotaCreditoReporte(int numeroFacturaOrigen, int sucursal, string rncEmisor, string encfNotaCredito)
        {
            await using var connection = new SqlConnection(_seguridadConnectionString);
            await connection.OpenAsync();

            NotaCreditoReporteViewModel data = null;

            // La NC se identifica por su e-NCF (del log de la NC) + RNC del emisor: sin tomar la de otra empresa ni un intento rechazado
            await using (var cmdEnc = new SqlCommand(@"
SELECT TOP (1)
    ENCF, ENCF_REFERENCIA, NOMBRE_CLIENTE, NUM_RNC, FECHA_FACTURA,
    SUB_TOTAL, IMPUESTO, TOTAL, ENCF_FECHA_FIRMA, ENCF_CODIGO_SEGURIDAD,
    FECHA_DOC_REFERENCIA, COD_MODIFICACION
FROM PIVOT_FACTURAS_ENC
WHERE ENCF = @encf AND RNC_EMISOR = @rncEmisor AND NUM_DOCUMENTO = @numeroFactura AND COD_SUCURSAL = @sucursal AND TIPO_DOCUMENTO = 'NC'
ORDER BY FECHA_REGISTRO DESC", connection))
            {
                cmdEnc.Parameters.AddWithValue("@encf", encfNotaCredito ?? "");
                cmdEnc.Parameters.AddWithValue("@rncEmisor", rncEmisor ?? "");
                cmdEnc.Parameters.AddWithValue("@numeroFactura", numeroFacturaOrigen.ToString());
                cmdEnc.Parameters.AddWithValue("@sucursal", sucursal);

                await using var reader = await cmdEnc.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    return null;

                data = new NotaCreditoReporteViewModel
                {
                    Encf = reader.IsDBNull(reader.GetOrdinal("ENCF")) ? "" : reader.GetString(reader.GetOrdinal("ENCF")),
                    EncfReferencia = reader.IsDBNull(reader.GetOrdinal("ENCF_REFERENCIA")) ? "" : reader.GetString(reader.GetOrdinal("ENCF_REFERENCIA")),
                    NombreCliente = reader.IsDBNull(reader.GetOrdinal("NOMBRE_CLIENTE")) ? "" : reader.GetString(reader.GetOrdinal("NOMBRE_CLIENTE")),
                    RncCliente = reader.IsDBNull(reader.GetOrdinal("NUM_RNC")) ? "" : reader.GetString(reader.GetOrdinal("NUM_RNC")),
                    FechaEmision = reader.GetDateTime(reader.GetOrdinal("FECHA_FACTURA")),
                    SubTotal = reader.GetDecimal(reader.GetOrdinal("SUB_TOTAL")),
                    Impuesto = reader.GetDecimal(reader.GetOrdinal("IMPUESTO")),
                    Total = reader.GetDecimal(reader.GetOrdinal("TOTAL")),
                    Condicion = "",
                    FechaNcfModificado = reader.IsDBNull(reader.GetOrdinal("FECHA_DOC_REFERENCIA")) ? (DateTime?)null : Convert.ToDateTime(reader["FECHA_DOC_REFERENCIA"]),
                    CodigoModificacion = reader.IsDBNull(reader.GetOrdinal("COD_MODIFICACION")) ? (int?)null : Convert.ToInt32(reader["COD_MODIFICACION"])
                };

                // Firma y código guardados en la copia local (pueden venir vacíos); el controlador los usa para reconstruir el QR
                if (!reader.IsDBNull(reader.GetOrdinal("ENCF_FECHA_FIRMA")))
                    data.FechaFirma = reader.GetDateTime(reader.GetOrdinal("ENCF_FECHA_FIRMA")).ToString("dd-MM-yyyy HH:mm:ss", CultureInfo.InvariantCulture);
                if (!reader.IsDBNull(reader.GetOrdinal("ENCF_CODIGO_SEGURIDAD")))
                    data.CodigoSeguridad = reader.GetString(reader.GetOrdinal("ENCF_CODIGO_SEGURIDAD")).Trim();
            }

            // Pagos reales de la factura de origen (tipo documento 'F'); si no hay, la plantilla no muestra la sección
            foreach (var pago in GetDetallesPagoFactura(numeroFacturaOrigen, "F"))
                data.Pagos.Add(new NotaCreditoPagoReporte { Descripcion = pago.Descripcion_Tipo_Pago, Monto = pago.Monto_Pago });

            await using (var cmdDet = new SqlCommand(@"
SELECT COD_PRODUCTO, DESCRIPCION, UND_MEDIDA, TIPO_PRODUCTO, CANTIDAD, PRECIO, IMPUESTO, TOTAL, IND_EXENTO, TASA_IMPUESTO
FROM PIVOT_FACTURAS_DET
WHERE ENCF = @encf AND RNC_EMISOR = @rncEmisor AND NUM_DOCUMENTO = @numeroFactura AND TIPO_DOCUMENTO = 'NC'", connection))
            {
                cmdDet.Parameters.AddWithValue("@encf", encfNotaCredito ?? "");
                cmdDet.Parameters.AddWithValue("@rncEmisor", rncEmisor ?? "");
                cmdDet.Parameters.AddWithValue("@numeroFactura", numeroFacturaOrigen.ToString());

                await using var reader = await cmdDet.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    data.Detalle.Add(new NotaCreditoDetalleReporte
                    {
                        CodProducto = reader.IsDBNull(reader.GetOrdinal("COD_PRODUCTO")) ? "" : reader.GetString(reader.GetOrdinal("COD_PRODUCTO")),
                        Descripcion = reader.IsDBNull(reader.GetOrdinal("DESCRIPCION")) ? "" : reader.GetString(reader.GetOrdinal("DESCRIPCION")),
                        UndMedida = reader.IsDBNull(reader.GetOrdinal("UND_MEDIDA")) ? "" : reader.GetString(reader.GetOrdinal("UND_MEDIDA")),
                        TipoProducto = reader.IsDBNull(reader.GetOrdinal("TIPO_PRODUCTO")) ? "" : Convert.ToInt32(reader["TIPO_PRODUCTO"]).ToString(),
                        Cantidad = reader.GetDecimal(reader.GetOrdinal("CANTIDAD")),
                        Precio = reader.GetDecimal(reader.GetOrdinal("PRECIO")),
                        Impuesto = reader.GetDecimal(reader.GetOrdinal("IMPUESTO")),
                        Total = reader.GetDecimal(reader.GetOrdinal("TOTAL")),
                        Exento = !reader.IsDBNull(reader.GetOrdinal("IND_EXENTO")) && reader["IND_EXENTO"].ToString().Trim().ToUpper() == "S",
                        TasaImpuesto = reader.IsDBNull(reader.GetOrdinal("TASA_IMPUESTO")) ? 0 : Convert.ToDecimal(reader["TASA_IMPUESTO"])
                    });
                }
            }

            // Montos tal como se transmitieron: gravado = total - ITBIS de las líneas con ITBIS; exento = total de las líneas exentas
            foreach (var d in data.Detalle)
            {
                if (d.Exento) data.MontoExento += d.Total;
                else
                {
                    data.MontoGravado += d.Total - d.Impuesto;
                    if (d.TasaImpuesto > 0) data.TasaItbis = d.TasaImpuesto;
                }
            }

            return data;
        }

        /// <summary>
        /// Datos de la Nota de Crédito del proveedor 1 (EasyConexión) para el PDF. El proveedor 1 no escribe en PIVOT: se arma desde
        /// las tablas de la empresa (Facturas, Detalle_Facturas, pagos) y el log de la NC, con los mismos criterios con que se armó el
        /// pedido (FacEDGIService.MapearFacturaARequest): comprador con RNC y nombre solo en E31/44/45 (los demás, "Consumidor Final"),
        /// línea con el descuento ya aplicado, ITBIS incluido o sumado según el parámetro de la empresa, y E44 exento.
        /// Null si la factura no existe o no tiene líneas. Firma y código del QR los asigna el controlador desde log.QR_Url.
        /// </summary>
        public async Task<NotaCreditoReporteViewModel> ObtenerNotaCreditoReporteProveedor1(int numeroFactura, int sucursal, LogFacturaElectronica logNc)
        {
            var origen = await ObtenerFacturaOrigenNotaCredito(numeroFactura, sucursal);
            if (origen == null || logNc == null || string.IsNullOrWhiteSpace(logNc.VoucherNumber_DGII))
                return null;

            // Líneas: con la factura aún activa (NC pendiente) son las 'A'. Ya anulada, Proc_Anular_Factura las pasó a 'X' y puso
            // Fecha_registro = momento de la anulación (igual que Facturas.Fecha_Registro): se toman las 'X' de esa ventana de +-5 minutos,
            // para no incluir líneas quitadas antes (rebaja/edición) que también quedaron en 'X' con otra fecha. Si la ventana no trae
            // nada (anulaciones antiguas sin ese ajuste) se toman todas las 'X' del literal.
            List<DetalleFactura> lineas;
            if (string.Equals(origen.Estado, "A", StringComparison.OrdinalIgnoreCase))
                lineas = origen.Detalles;
            else
            {
                lineas = await LeerLineasAnuladasNotaCredito(numeroFactura, origen.Literal, origen.FechaRegistro, true);
                if (lineas.Count == 0)
                    lineas = await LeerLineasAnuladasNotaCredito(numeroFactura, origen.Literal, origen.FechaRegistro, false);
            }
            if (lineas.Count == 0)
                return null;

            var exigeComprador = origen.NcfTipoNumero == 31 || origen.NcfTipoNumero == 44 || origen.NcfTipoNumero == 45;
            var esExento = origen.NcfTipoNumero == 44;
            var asumeItbis = true;
            try
            {
                var dtItbis = AsumeITBIS();
                if (dtItbis != null && dtItbis.Rows.Count > 0)
                    asumeItbis = string.Equals((Convert.ToString(dtItbis.Rows[0]["AsumeITBIS"]) ?? "").Trim(), "S", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[NC-PDF] No se pudo leer 'asume ITBIS' de la empresa; se usa 'S'");
            }
            if (esExento) asumeItbis = false;

            var nombreCliente = "Consumidor Final";
            if (exigeComprador)
            {
                nombreCliente = "Cliente";
                var clientes = Cliente_Consulta_Por_Id_Cliente(origen.IdCliente);
                if (clientes != null && clientes.Rows.Count > 0)
                {
                    var nombres = Convert.ToString(clientes.Rows[0]["Nombres"]);
                    var apellidos = Convert.ToString(clientes.Rows[0]["Apellidos"]);
                    nombreCliente = !string.IsNullOrEmpty(nombres) ? nombres : "Cliente";
                    if (!string.IsNullOrEmpty(apellidos)) nombreCliente += " " + apellidos;
                }
            }

            var data = new NotaCreditoReporteViewModel
            {
                Encf = logNc.VoucherNumber_DGII.Trim(),
                EncfReferencia = origen.NcfNumero,
                NombreCliente = nombreCliente,
                RncCliente = exigeComprador ? origen.RNC : "",
                // FechaEmision del QR de la NC; si no hay URL completa, la de envío (el servidor guarda hora UTC) a hora de RD
                FechaEmision = LeerFechaEmisionQr(logNc.QR_Url) ?? logNc.Fecha_Envio.AddHours(-4),
                // Fecha del NCF modificado: Proc_Anular_Factura pisa Facturas.Fecha_Registro con la hora de la anulación, así que la
                // fecha original sale del log de la factura (FechaEmision de su QR; si no, su Fecha_Envio a hora de RD)
                FechaNcfModificado = await ObtenerFechaEmisionFacturaOrigen(numeroFactura, origen),
                CodigoModificacion = 1,   // lo que se envía: ModifReasonId = 1 (anulación total)
                Impuesto = origen.Itbis,
                Total = origen.Total,
                Condicion = ""
            };

            foreach (var d in lineas)
            {
                var itbis = esExento ? 0m : d.Itbis;
                var bruto = asumeItbis ? d.SubTotal + d.Descuento + d.Itbis : d.SubTotal + d.Descuento;
                var (monto, precioUnitario) = DescuentoComprobante.AplicarEnLinea(bruto, d.Precio, d.Cantidad, d.Descuento);
                data.Detalle.Add(new NotaCreditoDetalleReporte
                {
                    CodProducto = d.IdEquipo ?? "",
                    Descripcion = d.Descripcion ?? "",
                    UndMedida = "",
                    TipoProducto = d.IdTipo.ToString(),
                    Cantidad = d.Cantidad,
                    Precio = precioUnitario,
                    Impuesto = itbis,
                    Total = asumeItbis ? monto : monto + itbis,   // el valor de la línea siempre incluye su ITBIS
                    Exento = esExento,
                    TasaImpuesto = esExento ? 0m : 18m
                });
            }

            data.SubTotal = data.Detalle.Sum(x => x.Total);
            foreach (var d in data.Detalle)
            {
                if (d.Exento) data.MontoExento += d.Total;
                else
                {
                    data.MontoGravado += d.Total - d.Impuesto;
                    data.TasaItbis = d.TasaImpuesto;
                }
            }

            // Pagos reales de la factura (tipo documento 'F'); si no hay, la plantilla no muestra la sección
            foreach (var pago in GetDetallesPagoFactura(numeroFactura, "F"))
                data.Pagos.Add(new NotaCreditoPagoReporte { Descripcion = pago.Descripcion_Tipo_Pago, Monto = pago.Monto_Pago });

            return data;
        }

        /// <summary>Líneas 'X' de la factura (número + literal); con ventana, solo las de +-5 minutos de la fecha de anulación.</summary>
        private async Task<List<DetalleFactura>> LeerLineasAnuladasNotaCredito(int numeroFactura, string literal, DateTime fechaAnulacion, bool conVentana)
        {
            var lista = new List<DetalleFactura>();
            await using var connection = new SqlConnection(_connectionStrings);
            await connection.OpenAsync();
            await using var cmd = new SqlCommand(@"
SELECT ID_Equipo, Descripcion, ID_Tipo, cantidad, precio, SubTotal, Descuento, Itbis, Total
  FROM Detalle_Facturas
 WHERE Numero_Factura = @numero AND LiteralF = @literalF AND Estado = 'X'
   AND (@conVentana = 0 OR Fecha_registro BETWEEN DATEADD(MINUTE, -5, @fecha) AND DATEADD(MINUTE, 5, @fecha))", connection);
            cmd.Parameters.AddWithValue("@numero", numeroFactura);
            cmd.Parameters.AddWithValue("@literalF", literal + numeroFactura.ToString());
            cmd.Parameters.AddWithValue("@conVentana", conVentana ? 1 : 0);
            cmd.Parameters.AddWithValue("@fecha", fechaAnulacion);

            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                lista.Add(new DetalleFactura
                {
                    NumeroFactura = numeroFactura,
                    IdEquipo = Convert.ToString(reader["ID_Equipo"]),
                    Descripcion = Convert.ToString(reader["Descripcion"]),
                    IdTipo = Convert.ToInt32(reader["ID_Tipo"]),
                    Cantidad = Convert.ToInt32(reader["cantidad"]),
                    Precio = Convert.ToDecimal(reader["precio"]),
                    SubTotal = Convert.ToDecimal(reader["SubTotal"]),
                    Descuento = Convert.ToDecimal(reader["Descuento"]),
                    Itbis = Convert.ToDecimal(reader["Itbis"]),
                    Total = Convert.ToDecimal(reader["Total"]),
                });
            }
            return lista;
        }

        /// <summary>
        /// Fecha de emisión original de la factura modificada, desde su log (literal real, o "A" en facturas antiguas; el e-NCF del log debe
        /// coincidir con el de la factura): FechaEmision de la URL completa del timbre; si no hay, Fecha_Envio a hora de RD. Null si no hay log.
        /// </summary>
        private async Task<DateTime?> ObtenerFechaEmisionFacturaOrigen(int numeroFactura, FacturaOrigenNotaCredito origen)
        {
            foreach (var literal in new[] { origen.Literal, "A" }.Distinct())
            {
                var log = await GetLogFacturaElectronica(numeroFactura, literal);
                if (log == null || !string.Equals(log.VoucherNumber_DGII?.Trim(), origen.NcfNumero, StringComparison.OrdinalIgnoreCase))
                    continue;
                return LeerFechaEmisionQr(log.QR_Url) ?? log.Fecha_Envio.AddHours(-4);
            }
            return null;
        }

        /// <summary>FechaEmision (dd-MM-yyyy) de una URL completa del timbre; null si la URL no la trae (URL corta o vacía).</summary>
        private static DateTime? LeerFechaEmisionQr(string qrUrl)
        {
            if (string.IsNullOrWhiteSpace(qrUrl)) return null;
            try
            {
                var valor = System.Web.HttpUtility.ParseQueryString(new Uri(qrUrl).Query)["FechaEmision"];
                if (DateTime.TryParseExact(valor, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
                    return fecha;
            }
            catch { /* URL no válida: se usa la otra fuente */ }
            return null;
        }

        /// <summary>
        /// Obtiene todas las facturas MIXTO (ID_Tipo_Pagos = 6) en el período especificado
        /// </summary>
        public DataTable GetFacturasMixtoEnPeriodo(FacturaFilter filtro)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = @"
                    SELECT
                        F.Numero_Factura,
                        F.Total,
                        F.ID_Sucursal,
                        F.ID_Vendedor
                    FROM Facturas F
                    WHERE CAST(F.Fecha_Registro AS DATE) BETWEEN CAST(@Fecha_Inicio AS DATE) AND CAST(@Fecha_Final AS DATE)
                        AND F.ID_Sucursal = @Almacen
                        AND F.Estado = @EstadoFactura
                        AND F.ID_Tipo_Pagos = 6
                        AND (@IdVendedor = 0 OR F.ID_Vendedor = @IdVendedor)
                    ORDER BY F.Numero_Factura DESC";

                cmd.CommandType = CommandType.Text;
                cmd.Parameters.AddWithValue("@Fecha_Inicio", filtro.FechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", filtro.FechaFinal);
                cmd.Parameters.AddWithValue("@Almacen", filtro.Almacen);
                cmd.Parameters.AddWithValue("@EstadoFactura", filtro.EstadoFactura ?? "");
                cmd.Parameters.AddWithValue("@IdVendedor", filtro.IdVendedor);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        #region Accesorios
        /// <summary>
        /// Return a equipo by Imei
        /// Author: Xavier Mejia
        /// Date: 6.Oct.2022
        /// </summary>
        /// <param name="id">The id accesorio</param>
        /// <returns>
        /// DataTable
        /// </returns>
        public DataTable GetAccesorioById(int id)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Proc_Accesorios_Consulta_Id", cn);
                DataTable dt = new DataTable();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@id", id);

                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();

                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        /// <summary>
        ///
        /// Author: Xavier Mejia
        /// Date: 8.Oct.2022
        /// </summary>
        /// <param name="accesorio">The accesorio model</param>
        /// <returns>
        /// DataTable
        /// </returns>
        public DataTable UpdateAccesorio(AccesorioDTO accesorio)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Accesorios_Modifica", cn);
                DataTable dt = new DataTable();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Accesorio", accesorio.ID);
                cmd.Parameters.AddWithValue("@Codigo", accesorio.Codigo);
                cmd.Parameters.AddWithValue("@Descripcion_Accesorio", accesorio.DescripcionAccesorio);
                cmd.Parameters.AddWithValue("@Precio_Por_Mayor", accesorio.PrecioPorMayor);
                cmd.Parameters.AddWithValue("@Precio_Detalle", accesorio.PrecioDetalle);
                cmd.Parameters.AddWithValue("@Estado", accesorio.Estado);
                cmd.Parameters.AddWithValue("@Cantidad", accesorio.Cantidad);
                cmd.Parameters.AddWithValue("@Costo_Equipo", accesorio.CostoEquipo);
                cmd.Parameters.AddWithValue("@Usuario", accesorio.Usuario);

                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();
                _sync.Ejecutar("Accesorios_Modifica", cmd.Parameters);

                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        /// <summary>Accesorios que ya existen con el mismo modelo y la misma descripcion (para no registrarlo de nuevo).</summary>
        public DataTable Accesorio_Coincidencias(int idModelo, string descripcion, int idAlmacen)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Accesorio_Coincidencias", cn);
                DataTable dt = new DataTable();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Modelo", idModelo);
                cmd.Parameters.AddWithValue("@Descripcion", descripcion ?? "");
                cmd.Parameters.AddWithValue("@ID_Almacen", idAlmacen);

                da.Fill(dt);
                cn.Close();

                return dt;
            }
            catch (Exception)
            {
                throw;
            }
            finally
            {
                if (cn.State == ConnectionState.Open) cn.Close();
            }
        }
        /// <summary>Suma cantidad a un accesorio existente (movimiento ENTRADA). Se replica en la espejo.</summary>
        public DataTable Accesorio_Sumar_Existencia(AccesorioSumarDTO datos)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Accesorio_Sumar_Existencia", cn);
                DataTable dt = new DataTable();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Accesorio", datos.IdAccesorio);
                cmd.Parameters.AddWithValue("@Cantidad", datos.Cantidad);
                cmd.Parameters.AddWithValue("@Usuario", datos.Usuario ?? "");
                cmd.Parameters.AddWithValue("@Costo_Equipo", (object)datos.CostoEquipo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Precio_Por_Mayor", (object)datos.PrecioPorMayor ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Precio_Detalle", (object)datos.PrecioDetalle ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Actualizar_Precios", datos.ActualizarPrecios);

                da.Fill(dt);
                cn.Close();
                _sync.Ejecutar("Accesorio_Sumar_Existencia", cmd.Parameters);

                return dt;
            }
            catch (Exception)
            {
                throw;
            }
            finally
            {
                if (cn.State == ConnectionState.Open) cn.Close();
            }
        }
        public DataTable GetAccesorios(Paginate paginate,string accesorio, int almacen)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Proc_Accesorios_Consulta", cn);
                DataTable dt = new DataTable();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@PageIndex", paginate.PageIndex);
                cmd.Parameters.AddWithValue("@PageSize", paginate.PageSize);
                cmd.Parameters.AddWithValue("@filter", accesorio);
                cmd.Parameters.AddWithValue("@Criterio", almacen);

                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();

                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable GetAccesoriosVendidos(Paginate paginate, string filter, int almacen)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Proc_Accesorios_Vendidos_Consulta", cn);
                DataTable dt = new DataTable();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@id_sucursal", almacen);
                cmd.Parameters.AddWithValue("@Filter", filter);
                cmd.Parameters.AddWithValue("@Fecha_Inicio", paginate.FechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", paginate.FechaFinal);
                cmd.Parameters.AddWithValue("@PageIndex", paginate.PageIndex);
                cmd.Parameters.AddWithValue("@PageSize", paginate.PageSize);


                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();

                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Accesorio_Insert(Accesorio Accesorio)
        {
            try
            {
                cn.Open();

                SqlCommand cmd = cn.CreateCommand();
                DataTable dt = new DataTable();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.CommandText = "Accesorio_Insert";

                cmd.Parameters.AddWithValue("@Imei_Equipo", Accesorio.Imei_Equipo);
                cmd.Parameters.AddWithValue("@ID_Modelo", Accesorio.ID_Modelo);
                cmd.Parameters.AddWithValue("@Numero_de_Factura", Accesorio.codigo);
                cmd.Parameters.AddWithValue("@Descripcion_Accesorio", Accesorio.Descripcion_Accesorio);
                cmd.Parameters.AddWithValue("@ID_Almacen", Accesorio.ID_Almacen);
                cmd.Parameters.AddWithValue("@Cantidad", Accesorio.Cantidad);
                cmd.Parameters.AddWithValue("@Can_Max", Accesorio.Can_Max);
                cmd.Parameters.AddWithValue("@Can_Min", Accesorio.Can_Min);
                cmd.Parameters.AddWithValue("@Precio_Por_Mayor", Accesorio.Precio_Por_Mayor);
                cmd.Parameters.AddWithValue("@Precio_Detalle", Accesorio.Precio_Detalle);
                cmd.Parameters.AddWithValue("@Costo_Equipo", Accesorio.Costo_Equipo);
                cmd.Parameters.AddWithValue("@Codigo_Barra", Accesorio.Cod_Barra);
                cmd.Parameters.AddWithValue("@Disponible", Accesorio.Disponible);
                cmd.Parameters.AddWithValue("@Disponible_Detalle", Accesorio.Disponible_Detalle);
                cmd.Parameters.AddWithValue("@Usuario", Accesorio.Usuario);

                //cmd.ExecuteNonQuery();
                da.SelectCommand = cmd;
                da.Fill(dt);
                cn.Close();
                _sync.Ejecutar("Accesorio_Insert", cmd.Parameters);

                return dt;
            }
            catch (Exception)
            {
                throw;
            }

        }
        public DataTable ConsultaAccesorio(int Codigo)
        {
            try
            {
                cn.Open();

                Accesorio Accesorio = new Accesorio();
                SqlCommand comando = cn.CreateCommand();
                comando.CommandText = "Accesorios_Consulta_pk";
                comando.Parameters.AddWithValue("Codigo", Codigo);
                comando.CommandType = CommandType.StoredProcedure;

                SqlDataAdapter da = new SqlDataAdapter();
                da.SelectCommand = comando;
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                return dt;
            }
            catch (Exception)
            {
                throw;
            }

        }

        #endregion
        public DataTable Suplidor_Insert(Suplidor Suplidor)
        {
            cn.Open();

            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();

            cmd.CommandType = CommandType.StoredProcedure;
            cmd.CommandText = "Suplidores_Insert";

            cmd.Parameters.AddWithValue("@Nombres", Suplidor.Nombres);
            cmd.Parameters.AddWithValue("@Apellidos", Suplidor.Apellidos);
            cmd.Parameters.AddWithValue("@Numero_Telefono", Suplidor.Numero_Telefono);
            cmd.Parameters.AddWithValue("@Extencion", Suplidor.Extencion);
            cmd.Parameters.AddWithValue("@Email_Detalle", Suplidor.Email_Detalle);
            cmd.Parameters.AddWithValue("@Direccion_Detalle", Suplidor.Direccion_Detalle);
            cmd.Parameters.AddWithValue("@ID_Tipo_Telefono", Suplidor.ID_Tipo_Telefono);
            cmd.Parameters.AddWithValue("@ID_Tipo_Suplidor", Suplidor.ID_Tipo_Suplidor);
            cmd.Parameters.AddWithValue("@Usuario", Suplidor.Usuario);

            da.Fill(dt);
            cn.Close();
            _sync.Ejecutar("Suplidores_Insert", cmd.Parameters);
            return dt;
        }
        public DataTable Vendedor_Insert(Vendedor Vendedor)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();

                cmd.CommandType = CommandType.StoredProcedure;
                cmd.CommandText = "Vendedor_Insert";

                cmd.Parameters.AddWithValue("@Nombres", Vendedor.Nombres);
                cmd.Parameters.AddWithValue("@Apellidos", Vendedor.Apellidos);
                cmd.Parameters.AddWithValue("@Numero_Telefono", Vendedor.Numero_Telefono);
                cmd.Parameters.AddWithValue("@Extencion", Vendedor.Extencion);
                cmd.Parameters.AddWithValue("@Email_Detalle", Vendedor.Email_Detalle);
                cmd.Parameters.AddWithValue("@Direccion_Detalle", Vendedor.Direccion_Detalle);
                cmd.Parameters.AddWithValue("@ID_Tipo_Telefono", Vendedor.ID_Tipo_Telefono);
                cmd.Parameters.AddWithValue("@Usuario", Vendedor.Usuario);

                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Cliente_Insert(Clientes clientes)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.CommandText = "Cliente_Insert";

                cmd.Parameters.AddWithValue("@Nombres", clientes.Nombres);
                cmd.Parameters.AddWithValue("@Apellidos", clientes.Apellidos);
                cmd.Parameters.AddWithValue("@ID_Tipo_Cliente", clientes.ID_Tipo_Cliente);
                cmd.Parameters.AddWithValue("@ID_Canal", clientes.ID_Canal);
                cmd.Parameters.AddWithValue("@Numero_Telefono", clientes.Numero_Telefono);
                cmd.Parameters.AddWithValue("@Limite_Credito", clientes.Limite_Credito);
                cmd.Parameters.AddWithValue("@Extencion", clientes.Extencion);
                cmd.Parameters.AddWithValue("@Email_Detalle", clientes.Email_Detalle);
                cmd.Parameters.AddWithValue("@Direccion_Detalle", clientes.Direccion_Detalle);
                cmd.Parameters.AddWithValue("@ID_Tipo_Telefono", clientes.ID_Tipo_Telefono);
                cmd.Parameters.AddWithValue("@Usuario", clientes.Usuario);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable Cliente_Update(Clientes clientes)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.CommandText = "Cliente_Update";

                cmd.Parameters.AddWithValue("@ID_Cliente", clientes.ID_Cliente);
                cmd.Parameters.AddWithValue("@Nombres", clientes.Nombres);
                cmd.Parameters.AddWithValue("@Apellidos", clientes.Apellidos);
                cmd.Parameters.AddWithValue("@ID_Tipo_Cliente", clientes.ID_Tipo_Cliente);
                cmd.Parameters.AddWithValue("@ID_Canal", clientes.ID_Canal);
                cmd.Parameters.AddWithValue("@Numero_Telefono", clientes.Numero_Telefono);
                cmd.Parameters.AddWithValue("@Limite_Credito", clientes.Limite_Credito);
                cmd.Parameters.AddWithValue("@Extencion", clientes.Extencion);
                cmd.Parameters.AddWithValue("@Email_Detalle", clientes.Email_Detalle);
                cmd.Parameters.AddWithValue("@Direccion_Detalle", clientes.Direccion_Detalle);
                cmd.Parameters.AddWithValue("@ID_Tipo_Telefono", clientes.ID_Tipo_Telefono);
                cmd.Parameters.AddWithValue("@Usuario", clientes.Usuario);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Cliente_Consulta_Por_Id_Cliente(int id_Cliente)
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Cliente_Consulta_Por_Id_Cliente";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@IdCliente", id_Cliente);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        /// <summary>
        /// True si el cliente existe. Se usa para no guardar facturas/prefacturas con cliente en cero
        /// o inexistente (esas facturas no aparecen en la lista porque la consulta une con Clientes).
        /// </summary>
        public bool ClienteExiste(int idCliente)
        {
            if (idCliente <= 0) return false;

            using var cnCliente = new SqlConnection(_connectionStrings);
            using var cmd = new SqlCommand("SELECT COUNT(1) FROM dbo.Clientes WHERE ID_Cliente = @ID_Cliente", cnCliente);
            cmd.Parameters.AddWithValue("@ID_Cliente", idCliente);
            cnCliente.Open();
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        public DataTable Cliente_Consulta(string criterio)
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_Cliente_Consulta";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Criterio", criterio);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Cliente_FacturasPendientes(string FechaInicio, string FechaFin, string Criterio)
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "ObtenerClientesConFacturasPendientes";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@FechaInicio", FechaInicio);
                cmd.Parameters.AddWithValue("@FechaFin", FechaFin);
                cmd.Parameters.AddWithValue("@Criterio", Criterio);
                //cmd.Parameters.AddWithValue("@NombreCliente", criterio.NombreCliente);
                //cmd.Parameters.AddWithValue("@NumeroTelefono", criterio.NumeroTelefono);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Cliente_FacturasPendientesDetalle(int cliente)
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "ObtenerFacturasPendientesPorCliente";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Id_Cliente", cliente);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        /// <summary>
        /// Obtiene el historial de abonos/pagos de un cliente
        /// </summary>
        public DataTable ObtenerHistorialAbonos(int idCliente, string fechaInicio = null, string fechaFinal = null)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "sp_ObtenerHistorialAbonosCliente";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@IdCliente", idCliente);
                
                if (!string.IsNullOrEmpty(fechaInicio) && DateTime.TryParse(fechaInicio, out DateTime fechaInicioDate))
                {
                    cmd.Parameters.AddWithValue("@FechaInicio", fechaInicioDate);
                }
                else
                {
                    cmd.Parameters.AddWithValue("@FechaInicio", DBNull.Value);
                }

                if (!string.IsNullOrEmpty(fechaFinal) && DateTime.TryParse(fechaFinal, out DateTime fechaFinalDate))
                {
                    cmd.Parameters.AddWithValue("@FechaFinal", fechaFinalDate);
                }
                else
                {
                    cmd.Parameters.AddWithValue("@FechaFinal", DBNull.Value);
                }

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable GetTipo_Telefono_Lista()
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                DataTable dt = new DataTable();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Tipo_Telefonos_Cata_Consulta_Combo";
                cmd.CommandType = CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);

                da.Fill(dt);
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Tipos_Pagos_Cata_Consulta_Combo()
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Tipos_Pagos_Cata_Consulta_Combo";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable GetTipos_Factura_Lista()
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Tipos_Facturas_Consulta_Combo";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Accesorios_Consulta_Facturacion(int? Id_accesorio, int? id_sucu)
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_Accesorios_Consulta_Facturacion";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Accesorio", Id_accesorio);
                cmd.Parameters.AddWithValue("@id_sucu", id_sucu);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Vendedor_Consulta_Combo()
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_Vendedor_Consulta_Combo";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Get_Marcas_Combo()
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Marcas_Consulta_Combo";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Tipo_Cliente_Cata_Consulta_Combo()
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Tipo_Cliente_Cata_Consulta_Combo";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Tipo_Suplidor_Cata_Consulta_Combo()
        {

            ////SqlConnection cn = new SqlConnection(con);
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Tipos_Suplidor_Cata_Consulta_Combo";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Get_Tegnologia_Combo()
        {
            cn.Open();

            SqlCommand cmd = cn.CreateCommand();
            DataTable dt = new DataTable();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Tecnologias_Cata_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_Garantia_Equipo_Combo()
        {
            cn.Open();
            SqlCommand cmd = cn.CreateCommand();
            DataTable dt = new DataTable();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Garantias_Cata_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_Desbloqueado_Equipo_Combo()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Estados_Bloqueos_Cata_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;
            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_Condicion_Equipo_Combo()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Condicion_equipos_Cata_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_Almacen_Combo()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Almacen_Cata_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_Sucursal_Combo()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Sucursales_cata_Combo";
            cmd.CommandType = CommandType.StoredProcedure;
            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_StatusTaller_Combo()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Estados_Taller_Cata_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_Modelos_Combo(int? ID_Marca)
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Modelos_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            cmd.Parameters.AddWithValue("@criterio", ID_Marca);

            da.Fill(dt);
            cn.Close();
            return dt;
        }
        public DataTable Get_Suplidor_Combo()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Suplidor_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }

        #region Equipos

        public DataTable Equipo_Insert(Equipos Equipo)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();

                cmd.CommandText = "Proc_Equipos_Insert";
                cmd.CommandType = CommandType.StoredProcedure;

               cmd.Parameters.Add("@Imei", SqlDbType.VarChar, 30).Value = Equipo.Imei;
                cmd.Parameters.AddWithValue("@ID_Modelo", Equipo.ID_Modelo);
                cmd.Parameters.AddWithValue("@ID_Tecnologia", Equipo.ID_Tecnologia);
                cmd.Parameters.AddWithValue("@ID_Garantia", Equipo.ID_Garantia);
                cmd.Parameters.AddWithValue("@ID_Condicion", Equipo.ID_Condicion);
                cmd.Parameters.AddWithValue("@Numero_de_Factura", Equipo.Numero_de_Factura);
                cmd.Parameters.AddWithValue("@ID_Estado_Bloqueo", Equipo.ID_Estado_Bloqueo);
                cmd.Parameters.AddWithValue("@ID_Almacen", Equipo.ID_Almacen);
                cmd.Parameters.AddWithValue("@ID_Suplidor", Equipo.ID_Suplidor);
                cmd.Parameters.AddWithValue("@Precio_Por_Mayor", Equipo.Precio_Por_Mayor);
                cmd.Parameters.AddWithValue("@Precio_Detalle", Equipo.Precio_Detalle);
                cmd.Parameters.AddWithValue("@Costo_Equipo", Equipo.Costo_Equipo);
                cmd.Parameters.AddWithValue("@Desbloqueado", Equipo.Desbloqueado);
                cmd.Parameters.AddWithValue("@Disponible", Equipo.Disponible);
                cmd.Parameters.AddWithValue("@Nota_Adicional", Equipo.Nota_Adicional);
                cmd.Parameters.AddWithValue("@Usuario", Equipo.Usuario);
                cmd.Parameters.AddWithValue("@Fecha_registro", DateTime.Now);
                cmd.Parameters.AddWithValue("@Numero_Registro", Equipo.Numero_Registro);
                cmd.Parameters.AddWithValue("@comision_Detalle", Equipo.Comision_Detalle);
                cmd.Parameters.AddWithValue("@comision_Por_Mayor", Equipo.Comision_Por_Mayor);

                // Execute the query and fill the DataTable
                da.Fill(dt);

                cn.Close();
                _sync.Ejecutar("Proc_Equipos_Insert", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        // Rendimiento (Tarea 4.2): asincrono de punta a punta; conexion local que siempre se cierra.
        public Task<DataTable> GetEquiposDisponibleAsync(EquipoDisponibleFilterDTO equipoDisponibleFilterDTO)
        {
            return ConsultarSpAsync("Proc_Equipo_Disponible_Consulta", p =>
            {
                p.AddWithValue("@Almacen", equipoDisponibleFilterDTO.Almacen);
                p.AddWithValue("@Suplidor", equipoDisponibleFilterDTO.Suplidor);
                p.AddWithValue("@Imei", equipoDisponibleFilterDTO.Imei);
                p.AddWithValue("@ID_Modelo", equipoDisponibleFilterDTO.Modelo);
                p.AddWithValue("@Grupo", (object)equipoDisponibleFilterDTO.Grupo ?? DBNull.Value);
                // Solo se envia cuando se filtra por marca: una base sin el SP actualizado sigue funcionando sin cambios
                if (equipoDisponibleFilterDTO.Marca.HasValue && equipoDisponibleFilterDTO.Marca.Value > 0)
                    p.AddWithValue("@ID_Marca", equipoDisponibleFilterDTO.Marca.Value);
                p.AddWithValue("@PageIndex", equipoDisponibleFilterDTO.PageIndex);
                p.AddWithValue("@PageSize", equipoDisponibleFilterDTO.PageSize);
                p.AddWithValue("@Fecha_Inicio", equipoDisponibleFilterDTO.FechaInicio);
                p.AddWithValue("@Fecha_Final", equipoDisponibleFilterDTO.FechaFinal);
            });
        }
        public DataTable GetEquiposTranferidos(int? idTransferencia)
        {
            try
            {
                cn.Open();

                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new(cmd);
                DataTable dt = new();

                cmd.CommandText = "Proc_Equipo_Ultimos_Transferidos_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@id_Transferencia", idTransferencia);
                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }

        }

        public DataTable GetEquiposRecibidos(CriterioFilters filterData)
        {
            try
            {
                if (filterData.criterio != null) filterData.criterio = filterData.criterio.Trim();
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new(cmd);
                DataTable dt = new();

                cmd.CommandText = "Recepcion_equipos_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Criterio", filterData.criterio);
                cmd.Parameters.AddWithValue("@PageIndex", filterData.PageIndex);
                cmd.Parameters.AddWithValue("@PageSize", filterData.PageSize);
                cmd.Parameters.AddWithValue("@Fecha_Inicio", filterData.FechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", filterData.FechaFinal);
                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }

        }

        public DataTable GetEquiposRegistrados(int numeroRegistro)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new(cmd);
                DataTable dt = new();

                cmd.CommandText = "Sp_Rpt_Equipos_Registro";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_Registro", numeroRegistro);
                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        //public DataTable GetEquiposVendidos(EquipoVendidoFilter equipoVendidoFilter)
        //{
        //    try
        //    {
        //        cn.Open();

        //        SqlCommand cmd = cn.CreateCommand();
        //        SqlDataAdapter da = new SqlDataAdapter(cmd);
        //        DataTable dt = new DataTable();


        //        cmd.CommandText = "Proc_Equipo_Consulta_Vendidos";
        //        cmd.CommandType = CommandType.StoredProcedure;
        //        cmd.Parameters.AddWithValue("@Almacen", equipoVendidoFilter.Almacen);
        //        cmd.Parameters.AddWithValue("@Imei", equipoVendidoFilter.Imei);
        //        cmd.Parameters.AddWithValue("@Suplidor", equipoVendidoFilter.Suplidor);
        //        cmd.Parameters.AddWithValue("@Vendedor", equipoVendidoFilter.Vendedor);
        //        cmd.Parameters.addWithValue("@Telefono", equipoVendidoFilter.Telefono);
        //        cmd.Parameters.AddWithValue("@ID_Modelo", equipoVendidoFilter.Modelo);
        //        cmd.Parameters.AddWithValue("@PageIndex", equipoVendidoFilter.PageIndex);
        //        cmd.Parameters.AddWithValue("@PageSize", equipoVendidoFilter.PageSize);
        //        //cmd.Parameters.AddWithValue("@Fecha_Registro", equipoVendidoFilter.FechaRegistro);
        //        cmd.Parameters.AddWithValue("@Fecha_Inicio", equipoVendidoFilter.FechaInicio);
        //        cmd.Parameters.AddWithValue("@Fecha_Final", equipoVendidoFilter.FechaFinal);
        //        cmd.Parameters.AddWithValue("@Fecha_factura_Inicial", equipoVendidoFilter.FechaInicioFactura);
        //        cmd.Parameters.AddWithValue("@Fecha_factura_Final", equipoVendidoFilter.FechaFinalFactura);

        //        //cmd.Parameters.AddWithValue("@criterio", criterio);
        //        cmd.ExecuteNonQuery();
        //        da.Fill(dt);
        //        cn.Close();
        //        return dt;
        //    }
        //    catch (Exception ex)
        //    {

        //        throw;
        //    }

        //}
        // ===== Dashboard: widgets agrupados en la base (Fase 3). Asincronos y con conexion local que siempre se cierra. =====

        /// <summary>Ejecuta un SP de consulta y devuelve su resultado en un DataTable.</summary>
        private async Task<DataTable> ConsultarSpAsync(string sp, Action<SqlParameterCollection> parametros)
        {
            using var cn = new SqlConnection(_connectionStrings);
            using var cmd = new SqlCommand(sp, cn) { CommandType = CommandType.StoredProcedure };
            parametros(cmd.Parameters);
            await cn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();

            // Igual que SqlDataAdapter.Fill: columnas solo con nombre y tipo (DataTable.Load agregaria restricciones del
            // esquema: no nulos, solo lectura, longitud). Nombres repetidos se numeran como en Fill (Nombre1, Nombre2…).
            var dt = new DataTable();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                string nombre = reader.GetName(i);
                string unico = nombre;
                for (int n = 1; dt.Columns.Contains(unico); n++) unico = nombre + n;
                dt.Columns.Add(unico, reader.GetFieldType(i));
            }
            var valores = new object[reader.FieldCount];
            dt.BeginLoadData();
            while (await reader.ReadAsync())
            {
                reader.GetValues(valores);
                dt.LoadDataRow(valores, true);
            }
            dt.EndLoadData();
            return dt;
        }

        public Task<DataTable> GetDashboardTopModelosAsync(string fechaInicioFactura, string fechaFinalFactura, int almacen, int limite)
        {
            return ConsultarSpAsync("Proc_Dashboard_Top_Modelos", p =>
            {
                p.Add("@Fecha_factura_Inicial", SqlDbType.VarChar, 50).Value = fechaInicioFactura ?? "";
                p.Add("@Fecha_factura_Final", SqlDbType.VarChar, 50).Value = fechaFinalFactura ?? "";
                p.Add("@Almacen", SqlDbType.Int).Value = almacen;
                p.Add("@Limite", SqlDbType.Int).Value = limite;
            });
        }

        public Task<DataTable> GetDashboardTopModelosDetalleAsync(string modelo, string fechaInicioFactura, string fechaFinalFactura, int almacen)
        {
            return ConsultarSpAsync("Proc_Dashboard_Top_Modelos_Detalle", p =>
            {
                p.Add("@Modelo", SqlDbType.VarChar, 300).Value = modelo ?? "";
                p.Add("@Fecha_factura_Inicial", SqlDbType.VarChar, 50).Value = fechaInicioFactura ?? "";
                p.Add("@Fecha_factura_Final", SqlDbType.VarChar, 50).Value = fechaFinalFactura ?? "";
                p.Add("@Almacen", SqlDbType.Int).Value = almacen;
            });
        }

        public Task<DataTable> GetDashboardEquiposLentosAsync(DateTime ahora, int almacen, int limite)
        {
            return ConsultarSpAsync("Proc_Dashboard_Equipos_Lentos", p =>
            {
                p.Add("@Ahora", SqlDbType.DateTime).Value = ahora;
                p.Add("@Almacen", SqlDbType.Int).Value = almacen;
                p.Add("@Limite", SqlDbType.Int).Value = limite;
            });
        }

        public Task<DataTable> GetDashboardEquiposLentosDetalleAsync(string modelo, int almacen)
        {
            return ConsultarSpAsync("Proc_Dashboard_Equipos_Lentos_Detalle", p =>
            {
                p.Add("@Modelo", SqlDbType.VarChar, 300).Value = modelo ?? "";
                p.Add("@Almacen", SqlDbType.Int).Value = almacen;
            });
        }

        // Rendimiento (Tarea 4.2): asincrono de punta a punta; conexion local que siempre se cierra.
        public Task<DataTable> GetEquiposVendidosAsync(EquipoVendidoFilter f)
        {
            return ConsultarSpAsync("Proc_Equipo_Consulta_Vendidos", p =>
            {
                p.Add("@Almacen", SqlDbType.Int).Value = f.Almacen;
                p.Add("@Imei", SqlDbType.VarChar, 30).Value = f.Imei ?? "";
                p.Add("@Telefono", SqlDbType.BigInt).Value = f.Telefono;
                p.Add("@Suplidor", SqlDbType.VarChar, 150).Value = f.Suplidor ?? "";
                p.Add("@Vendedor", SqlDbType.VarChar, 150).Value = f.Vendedor ?? "";
                p.Add("@ID_Modelo", SqlDbType.Int).Value = f.Modelo;
                p.Add("@PageIndex", SqlDbType.Int).Value = f.PageIndex;
                p.Add("@PageSize", SqlDbType.Int).Value = f.PageSize;
                p.Add("@Fecha_Inicio", SqlDbType.VarChar, 50).Value = f.FechaInicio ?? "";
                p.Add("@Fecha_Final", SqlDbType.VarChar, 50).Value = f.FechaFinal ?? "";
                p.Add("@Fecha_factura_Inicial", SqlDbType.VarChar, 50).Value = f.FechaInicioFactura ?? "";
                p.Add("@Fecha_factura_Final", SqlDbType.VarChar, 50).Value = f.FechaFinalFactura ?? "";
            });
        }

        public DataTable Equipo_Busca_Disponible(string Equipo, int Id_Almacen)
        {
            try
            {
                cn.Open();

                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();


                cmd.CommandText = "Equipo_Busca_Disponible";
                cmd.CommandType = CommandType.StoredProcedure;

                cmd.Parameters.AddWithValue("@Equipo", Equipo);
                cmd.Parameters.AddWithValue("@ID_Almacen", Id_Almacen);
                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }

        }


        public SqlDataReader GetEquipoByImei(string imei)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Proc_Equipo_Imei_Transfiere_Consulta", cn);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@imei", imei);
                SqlDataReader dr = cmd.ExecuteReader();

                return dr;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public SqlDataReader GetEquipoUltimoIdTransferencia()
        {
            try
            {
                cn.Open();
                SqlCommand cmd = new SqlCommand("Proc_Equipo_Transferencia_Trans_Ultimo_Consulta", cn);

                SqlDataReader dr = cmd.ExecuteReader();

                cmd.CommandType = CommandType.StoredProcedure;
                return dr;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable GetTransferenciaEquipos(int? Sucursal_Salida, int? Sucursal_Destino, string FechaInicio, string FechaFinal)
        {
            try
            {
                cn.Open();

                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();


                cmd.CommandText = "Proc_Equipo_Transferencias_trans_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Sucursal_Salida", Sucursal_Salida);
                cmd.Parameters.AddWithValue("@Sucursal_Destino", Sucursal_Destino);
                cmd.Parameters.AddWithValue("@Fecha_Inicio", FechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", FechaFinal);
                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable GetDetalleTransferenciaEquipos(int IdTransferencia)
        {
            try
            {
                cn.Open();

                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();


                cmd.CommandText = "Proc_Equipo_Transferencias_Detalle_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@IdTransferencia", IdTransferencia);
                cmd.ExecuteNonQuery();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        #endregion
        public DataTable GetComprobantes_Combo()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "TIPO_RNC_Cata_Consulta_Combo";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }

        public DataTable AsumeITBIS()
        {
            cn.Open();
            DataTable dt = new DataTable();
            SqlCommand cmd = cn.CreateCommand();
            SqlDataAdapter da = new SqlDataAdapter(cmd);

            cmd.CommandText = "Asume_ITBIS_Consulta";
            cmd.CommandType = CommandType.StoredProcedure;

            da.Fill(dt);
            cn.Close();
            return dt;
        }

        public int UpdateAsumeITBIS(string asumeITBIS, string usuario)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Asume_ITBIS_Actualizar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@AsumeITBIS", asumeITBIS);
                cmd.Parameters.AddWithValue("@registro_Usuario", usuario);

                int result = cmd.ExecuteNonQuery();
                cn.Close();
                return result;
            }
            catch (Exception ex)
            {
                throw new Exception("Error al actualizar AsumeITBIS: " + ex.Message);
            }
        }

        public DataTable PostDetalleFactura(List<DetalleFactura> detalleFactura, int numeroFactura)
        {

            DataTable dt = new DataTable();
            using (cn)
            {
                SqlCommand cmd = new SqlCommand("Detalle_Factura_Insert", cn);
                cmd.CommandType = CommandType.StoredProcedure;

                cn.Open();

                foreach (var item in detalleFactura)
                {
                    cmd.Parameters.Clear();

                    cmd.Parameters.AddWithValue("@Numero_Factura", numeroFactura);
                    cmd.Parameters.AddWithValue("@ID_Equipo", item.IdEquipo);
                    cmd.Parameters.AddWithValue("@Descripcion", item.Descripcion);
                    cmd.Parameters.AddWithValue("@ID_Tipo", item.IdTipo);
                    cmd.Parameters.AddWithValue("@ID_Garantia", item.IdGarantia);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Factura", item.IdTipoFactura);
                    cmd.Parameters.AddWithValue("@ID_Vendedor", item.IdVendedor);
                    cmd.Parameters.AddWithValue("@SubTotal", item.SubTotal);
                    cmd.Parameters.AddWithValue("@cantidad", item.Cantidad);
                    cmd.Parameters.AddWithValue("@precio", item.Precio);
                    cmd.Parameters.AddWithValue("@Descuento", item.Descuento);
                    cmd.Parameters.AddWithValue("@Itbis", item.Itbis);
                    cmd.Parameters.AddWithValue("@Total", item.Total);
                    cmd.Parameters.AddWithValue("@Estado", "A");
                    //cmd.Parameters.AddWithValue("@Usuario", StaticClass.UsuarioLogin);
                    cmd.Parameters.AddWithValue("@Usuario", item.Usuario);
                    cmd.Parameters.AddWithValue("@fecha_registro", item.FechaRegistro);

                    cmd.ExecuteNonQuery();
                }

                cn.Close();

            }
            return dt;

        }

        public static List<T> BindList<T>(DataTable dt) where T : new()
        {
            var props = typeof(T).GetProperties();
            var l = new List<T>();

            foreach (DataRow dr in dt.Rows)
            {
                var ob = new T();

                foreach (var p in props)
                {
                    foreach (DataColumn dc in dt.Columns)
                    {
                        // Matching the columns with fields
                        if (p.Name == dc.ColumnName)
                        {
                            // Get the value from the datatable cell
                            object value = dr[dc.ColumnName];

                            if (value is DBNull)
                                break;

                            // Set the value into the object
                            p.SetValue(ob, value);
                            break;
                        }
                    }
                }

                l.Add(ob);
            }

            return l;
        }

        public Facturas PostFactura(Facturas Factura)
        {
            ArticuloLibre.RechazarEnFactura(Factura?.DetalleFacturaList?.Select(d => d.IdTipo));
            try
            {
                using (cn)
                {
                    SqlCommand cmd = new SqlCommand("facturas_Insert", cn);
                    cmd.CommandType = CommandType.StoredProcedure;
                    SqlDataAdapter da = new SqlDataAdapter(cmd);
                    cmd.Parameters.AddWithValue("@ID_Cliente", Factura.IdCliente);
                    cmd.Parameters.AddWithValue("@ID_Vendedor", Factura.IdVendedor);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Factura", Factura.IdTipoFactura);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Pagos", Factura.IdTipoPago);
                    cmd.Parameters.AddWithValue("@ID_Almacen", Factura.IdAlmacen);
                    cmd.Parameters.AddWithValue("@Cantidad_Articulos", Factura.CantidadArticulos);
                    cmd.Parameters.AddWithValue("@Itbis", Factura.Itbis);
                    cmd.Parameters.AddWithValue("@NFCTipoNumero", Factura.NcfTipoNumero);
                    cmd.Parameters.AddWithValue("@RNC", Factura.RNC);
                    cmd.Parameters.AddWithValue("@SubTotal", Factura.SubTotal);
                    cmd.Parameters.AddWithValue("@Abono", Factura.Abono);
                    cmd.Parameters.AddWithValue("@Tiempo_Credito", Factura.fechaLimitePago);
                    cmd.Parameters.AddWithValue("@Total", Factura.Total);
                    cmd.Parameters.AddWithValue("@Descuento", Factura.Descuento);
                    cmd.Parameters.AddWithValue("@Nota", Factura.Nota);
                    cmd.Parameters.AddWithValue("@Estado", "A");
                    cmd.Parameters.AddWithValue("@Usuario", Factura.Usuario);
                    cmd.Parameters.AddWithValue("@fecha_registro", Factura.FechaRegistro);
                    cn.Open();

                    SqlParameter numero_Factura = new SqlParameter("@Numero_factura", 0);
                    numero_Factura.Direction = ParameterDirection.Output;
                    cmd.Parameters.Add(numero_Factura);
                    cmd.ExecuteNonQuery();
                    Factura.NumeroFactura = Convert.ToInt32(cmd.Parameters["@Numero_factura"].Value.ToString());
                    cn.Close();

                    // Solo guardar detalles si hay artículos en la factura
                    if (Factura.DetalleFacturaList != null && Factura.DetalleFacturaList.Count > 0)
                    {
                        PostDetalleFactura(Factura.DetalleFacturaList, Factura.NumeroFactura);
                    }

                    return Factura;
                }
            }
            catch (Exception)
            {
                throw;
            }
        }
        /// <summary>
        /// El comprobante de una factura debe estar activo en la base de la sesión (TIPO_NFC.NFCTipoEstado = 1), igual que el listado
        /// que ve el usuario. Evita que un formulario armado con otra empresa (por ejemplo, otra pestaña con otra sesión) guarde en
        /// esta base una factura con un comprobante que aquí no se usa.
        /// </summary>
        private static void ValidarComprobanteActivo(SqlConnection connection, int ncfTipoNumero)
        {
            using var cmd = new SqlCommand("SELECT COUNT(1) FROM TIPO_NFC WHERE NFCTipoNumero = @tipo AND NFCTipoEstado = 1", connection);
            cmd.Parameters.AddWithValue("@tipo", ncfTipoNumero);
            if (Convert.ToInt32(cmd.ExecuteScalar()) == 0)
                throw new Exception("El tipo de comprobante seleccionado no está activo en esta empresa. Recargue la página (puede haber otra sesión abierta en otra pestaña) y vuelva a intentar.");
        }

        public Facturas PostFacturaConPagos(Facturas factura, List<DetallePagoDTO> detallesPagos)
        {
            // Antes de abrir la conexion: un articulo libre de cotizacion no se factura
            ArticuloLibre.RechazarEnFactura(factura?.DetalleFacturaList?.Select(d => d.IdTipo));
            using var connection = new SqlConnection(_connectionStrings);
            connection.Open();
            ValidarComprobanteActivo(connection, factura.NcfTipoNumero);
            using var transaction = connection.BeginTransaction();

            try
            {
                // 1. Insertar factura
                using (var cmd = new SqlCommand("facturas_Insert", connection, transaction))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@ID_Cliente", factura.IdCliente);
                    cmd.Parameters.AddWithValue("@ID_Vendedor", factura.IdVendedor);
                    cmd.Parameters.AddWithValue("@ID_Garantia", factura.IdGarantia);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Factura", factura.IdTipoFactura);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Pagos", factura.IdTipoPago);
                    cmd.Parameters.AddWithValue("@ID_Almacen", factura.IdAlmacen);
                    cmd.Parameters.AddWithValue("@Cantidad_Articulos", factura.CantidadArticulos);
                    cmd.Parameters.AddWithValue("@Itbis", factura.Itbis);
                    cmd.Parameters.AddWithValue("@NFCTipoNumero", factura.NcfTipoNumero);
                    cmd.Parameters.AddWithValue("@RNC", factura.RNC);
                    cmd.Parameters.AddWithValue("@SubTotal", factura.SubTotal);
                    cmd.Parameters.AddWithValue("@Abono", factura.Abono);
                    cmd.Parameters.AddWithValue("@Tiempo_Credito", factura.fechaLimitePago);
                    cmd.Parameters.AddWithValue("@Total", factura.Total);
                    cmd.Parameters.AddWithValue("@Descuento", factura.Descuento);
                    cmd.Parameters.AddWithValue("@Nota", factura.Nota);
                    cmd.Parameters.AddWithValue("@Estado", "A");
                    cmd.Parameters.AddWithValue("@Usuario", factura.Usuario);
                    cmd.Parameters.AddWithValue("@fecha_registro", factura.FechaRegistro);

                    var numeroFacturaParam = new SqlParameter("@Numero_factura", 0)
                    {
                        Direction = ParameterDirection.Output
                    };
                    cmd.Parameters.Add(numeroFacturaParam);
                    cmd.ExecuteNonQuery();
                    factura.NumeroFactura = Convert.ToInt32(numeroFacturaParam.Value.ToString());
                }

                // 2. Insertar detalle factura (artículos)
                if (factura.DetalleFacturaList != null && factura.DetalleFacturaList.Count > 0)
                {
                    using var cmdDetalle = new SqlCommand("Detalle_Factura_Insert", connection, transaction);
                    cmdDetalle.CommandType = CommandType.StoredProcedure;

                    foreach (var item in factura.DetalleFacturaList)
                    {
                        cmdDetalle.Parameters.Clear();
                        cmdDetalle.Parameters.AddWithValue("@Numero_Factura", factura.NumeroFactura);
                        cmdDetalle.Parameters.AddWithValue("@ID_Equipo", item.IdEquipo);
                        cmdDetalle.Parameters.AddWithValue("@Descripcion", item.Descripcion);
                        cmdDetalle.Parameters.AddWithValue("@ID_Tipo", item.IdTipo);
                        cmdDetalle.Parameters.AddWithValue("@ID_Garantia", item.IdGarantia);
                        cmdDetalle.Parameters.AddWithValue("@ID_Tipo_Factura", item.IdTipoFactura);
                        cmdDetalle.Parameters.AddWithValue("@ID_Vendedor", item.IdVendedor);
                        cmdDetalle.Parameters.AddWithValue("@SubTotal", item.SubTotal);
                        cmdDetalle.Parameters.AddWithValue("@cantidad", item.Cantidad);
                        cmdDetalle.Parameters.AddWithValue("@precio", item.Precio);
                        cmdDetalle.Parameters.AddWithValue("@Descuento", item.Descuento);
                        cmdDetalle.Parameters.AddWithValue("@Itbis", item.Itbis);
                        cmdDetalle.Parameters.AddWithValue("@Total", item.Total);
                        cmdDetalle.Parameters.AddWithValue("@Estado", "A");
                        cmdDetalle.Parameters.AddWithValue("@Usuario", item.Usuario);
                        cmdDetalle.Parameters.AddWithValue("@fecha_registro", item.FechaRegistro);
                        cmdDetalle.ExecuteNonQuery();
                    }
                }

                // 3. Insertar detalles de pago
                if (detallesPagos != null && detallesPagos.Count > 0)
                {
                    using var cmdPago = new SqlCommand("InsertDetallesPagoFactura", connection, transaction);
                    cmdPago.CommandType = CommandType.StoredProcedure;

                    foreach (var item in detallesPagos)
                    {
                        cmdPago.Parameters.Clear();
                        cmdPago.Parameters.AddWithValue("@Numero_Factura", factura.NumeroFactura);
                        cmdPago.Parameters.AddWithValue("@ID_Tipo_Pago", item.ID_Tipo_Pago);
                        cmdPago.Parameters.AddWithValue("@Monto_Pago", item.Monto_Pago);
                        cmdPago.Parameters.AddWithValue("@Numero_Referencia", item.Numero_Referencia ?? "");
                        cmdPago.Parameters.AddWithValue("@Observacion", item.Observacion ?? "");
                        cmdPago.Parameters.AddWithValue("@Tipo_Documento", "F");
                        cmdPago.ExecuteNonQuery();
                    }
                }

                // 4. Retencion de tarjeta (% y monto), en la misma transaccion
                using (var cmdRet = new SqlCommand(
                    "IF OBJECT_ID('dbo.Factura_Calcular_Retencion_Tarjeta','P') IS NOT NULL EXEC dbo.Factura_Calcular_Retencion_Tarjeta @Numero_Factura, @ID_Sucursal",
                    connection, transaction))
                {
                    cmdRet.Parameters.AddWithValue("@Numero_Factura", factura.NumeroFactura);
                    cmdRet.Parameters.AddWithValue("@ID_Sucursal", factura.IdAlmacen);
                    cmdRet.ExecuteNonQuery();
                }

                transaction.Commit();

                // Sync: marcar equipos como no disponibles en BD espejo
                if (factura.DetalleFacturaList != null)
                {
                    SincronizarDisponibilidad(factura.DetalleFacturaList.Select(item => item.IdEquipo), disponible: false);

                    // Sync: la cantidad de los accesorios vendidos baja tambien en la base par. Ya hay Commit: nada de esto puede lanzar.
                    try
                    {
                        var accesorios = factura.DetalleFacturaList
                            .Where(d => d.IdTipo == 2 && long.TryParse(d.IdEquipo?.Trim(), out _))
                            .Select(d => (IdAccesorio: long.Parse(d.IdEquipo.Trim()), Delta: -d.Cantidad))
                            .ToList();
                        if (accesorios.Count > 0)
                        {
                            // Mismo literal que usa Detalle_Factura_Insert para el documento del movimiento
                            string literal;
                            using (var cmdLit = new SqlCommand(
                                "SELECT TOP 1 Literal FROM Facturas WHERE Codigo = (SELECT MAX(Codigo) FROM Facturas WHERE Numero_Factura = @nf) AND Estado = 'A'", connection))
                            {
                                cmdLit.Parameters.AddWithValue("@nf", factura.NumeroFactura);
                                literal = Convert.ToString(cmdLit.ExecuteScalar());
                            }
                            SincronizarCantidadAccesorios(accesorios, "VENTA_D", literal + factura.NumeroFactura, factura.Usuario);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "[SYNC-FALLO] No se pudieron preparar los accesorios de la factura {Factura} para la base par", factura.NumeroFactura);
                    }
                }

                return factura;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public FilterAnulaFactura PostAnulaFactura(FilterAnulaFactura Factura)
        {
            try
            {
                using (cn)
                {
                    SqlCommand cmd = new SqlCommand("Proc_Anular_Factura", cn);
                    cmd.CommandType = CommandType.StoredProcedure;
                    SqlDataAdapter da = new SqlDataAdapter(cmd);
                    cmd.Parameters.AddWithValue("@NumeroFactura", Factura.NumeroFactura);
                    cmd.Parameters.AddWithValue("@IdSucursal", Factura.IDsucursal);
                    cmd.Parameters.AddWithValue("@Usuario", Factura.Usuario);
                    cmd.Parameters.AddWithValue("@Motivo", (object)Factura.Motivo ?? DBNull.Value);
                    cn.Open();

                    // Sync: leer ANTES del SP (despues las lineas quedan en 'X') los equipos y accesorios activos de ESTA factura y sucursal
                    var imeis = new List<string>();
                    var accesorios = new List<(long IdAccesorio, int Delta)>();
                    string documento = null;
                    try
                    {
                        using var cmdRead = new SqlCommand(
                            @"SELECT d.ID_Tipo, d.ID_Equipo, d.Cantidad, f.Literal
                                FROM Detalle_Facturas d
                                JOIN Facturas f ON f.Numero_Factura = d.Numero_Factura
                                               AND d.LiteralF = f.Literal + CONVERT(VARCHAR(10), f.Numero_Factura)
                               WHERE f.Numero_Factura = @nf AND f.ID_Sucursal = @suc
                                 AND d.Estado = 'A' AND d.ID_Tipo IN (1, 2)", cn);
                        cmdRead.Parameters.AddWithValue("@nf", Factura.NumeroFactura);
                        cmdRead.Parameters.AddWithValue("@suc", Convert.ToInt32(Factura.IDsucursal));
                        using var reader = cmdRead.ExecuteReader();
                        while (reader.Read())
                        {
                            documento = Convert.ToString(reader["Literal"]) + Factura.NumeroFactura;
                            string idEquipo = Convert.ToString(reader["ID_Equipo"])?.Trim();
                            if (Convert.ToInt32(reader["ID_Tipo"]) == 1)
                                imeis.Add(idEquipo);
                            else if (long.TryParse(idEquipo, out var idAcc))
                                accesorios.Add((idAcc, Convert.ToInt32(reader["Cantidad"])));
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "[SYNC-FALLO] No se pudieron leer los equipos y accesorios de la factura {Factura} (sucursal {Sucursal}) para la base par", Factura.NumeroFactura, Factura.IDsucursal);
                        accesorios.Clear();
                    }

                    cmd.ExecuteNonQuery();

                    // Sync: solo si el SP termino bien
                    SincronizarDisponibilidad(imeis, disponible: true);
                    if (accesorios.Count > 0)
                        SincronizarCantidadAccesorios(accesorios, "ANULACION_FACTURA", documento, Factura.Usuario);

                    cn.Close();
                    return Factura;
                }
            }
            catch (Exception)
            {
                throw;
            }
        }
        // Una factura con comprobante solo se anula completa con nota de crédito: no admite cambios ni rebajas de artículo.
        // Si la factura no se encuentra no bloquea (se deja el comportamiento actual).
        private void ValidarFacturaSinComprobante(int numeroFactura, string idSucursal)
        {
            bool conSucursal = int.TryParse(idSucursal, out var sucursal);
            bool conComprobante = false;
            using (var cnVal = new SqlConnection(_connectionStrings))
            using (var cmd = new SqlCommand(@"
SELECT TOP (1) NCF_NUMERO, NFCTipoNumero
  FROM Facturas
 WHERE Numero_Factura = @numero" + (conSucursal ? " AND ID_Sucursal = @sucursal" : "") + @"
 ORDER BY Codigo DESC", cnVal))
            {
                cmd.Parameters.AddWithValue("@numero", numeroFactura);
                if (conSucursal) cmd.Parameters.AddWithValue("@sucursal", sucursal);
                cnVal.Open();
                using (var reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        string ncf = reader.IsDBNull(0) ? "" : Convert.ToString(reader[0]).Trim();
                        string tipo = reader.IsDBNull(1) ? "" : Convert.ToString(reader[1]).Trim();
                        conComprobante = ncf != "" || (tipo != "" && tipo != "0");
                    }
                }
            }
            if (conComprobante)
                throw new Exception("No se puede modificar un artículo de una factura con comprobante. Emita una nota de crédito para anular la factura completa.");
        }
        public string EditaDetalleFactura(EditaDetalleFactura EditaDetalleFactura)
        {
            ValidarFacturaSinComprobante(EditaDetalleFactura.NumeroFactura, EditaDetalleFactura.IDsucursal);
            try
            {
                // Crear comando SQL
                using (SqlCommand cmd = new SqlCommand("Detalle_Factura_Cambia_IMEI", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    // Agregar solo el par�metro de entrada @imei
                    cmd.Parameters.AddWithValue("@IMEI", EditaDetalleFactura.EquipoActual);
                    cmd.Parameters.AddWithValue("@IMEI_Nuevo", EditaDetalleFactura.EquipoNuevo);
                    cmd.Parameters.AddWithValue("@Numero_Factura", EditaDetalleFactura.NumeroFactura);
                    cmd.Parameters.AddWithValue("@Usuario", EditaDetalleFactura.Usuario);

                    // Crear el par�metro de salida para el mensaje
                    SqlParameter mensajeParam = new SqlParameter("@mensaje", SqlDbType.VarChar, 255)
                    {
                        Direction = ParameterDirection.Output  // Definir como par�metro de salida
                    };
                    cmd.Parameters.Add(mensajeParam);  // Solo agregar el par�metro de salida

                    // Abrir la conexi�n
                    cn.Open();
                    cmd.ExecuteNonQuery();
                    cn.Close();

                    // Sync (un solo lote, todo o nada): IMEI que regresa → disponible; IMEI nuevo que sale → no disponible
                    SincronizarDisponibilidad(new List<(string Imei, bool DisponibleEsperado)>
                    {
                        (EditaDetalleFactura.EquipoActual, true),
                        (EditaDetalleFactura.EquipoNuevo, false),
                    });

                    string mensaje = mensajeParam.Value.ToString();

                    return mensaje;
                }
            }
            catch (Exception ex)
            {
                throw new Exception("Error al intentar eliminar el equipo", ex);
            }
        }
        public string RebajaEquipo(RebajaEquipoModel model)
        {
            ValidarFacturaSinComprobante(model.NumeroFactura, model.IDsucursal);
            try
            {
                using (SqlCommand cmd = new SqlCommand("Proc_Detalle_Factura_Elimina_Equipo", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    cmd.Parameters.AddWithValue("@imei", model.imei);
                    cmd.Parameters.AddWithValue("@numero_Factura", model.NumeroFactura);
                    cmd.Parameters.AddWithValue("@IdSucursal", model.IDsucursal);
                    cmd.Parameters.AddWithValue("@Usuario", model.Usuario);

                    cn.Open();

                    using (var reader = cmd.ExecuteReader())
                    {
                        string mensaje;
                        if (reader.Read())
                            mensaje = reader["mensaje"].ToString();
                        else
                            mensaje = "Equipo rebajado correctamente.";

                        reader.Close();
                        // Sync: el equipo rebajado vuelve a estar disponible (se copia su estado real al espejo)
                        SincronizarDisponibilidad(new[] { model.imei }, disponible: true);
                        return mensaje;
                    }
                }
            }
            catch (Exception ex)
            {
                throw new Exception("Error al rebajar el equipo: " + ex.Message, ex);
            }
            finally
            {
                if (cn.State == ConnectionState.Open)
                    cn.Close();
            }
        }

        public DataTable Equipo_Consulta_Ultimo_Registro()
        {
            cn.Open();

            try
            {
                DataTable dt = new DataTable();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandText = "Equipo_Consulta_Ultimo_Registro";
                cmd.CommandType = CommandType.StoredProcedure;

                da.Fill(dt);
                cn.Close();
                return dt;

            }
            catch (Exception)
            {
                throw;
            }


        }

        public DataTable GetEquipoPreciosEstatusByImei(string imei)
        {
            cn.Open();

            try
            {
                DataTable dt = new DataTable();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandText = "Proc_Equipo_Consulta_Imei";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@criterio", imei);
                da.Fill(dt);
                cn.Close();
                return dt;

            }
            catch (Exception)
            {
                throw;
            }
        }
        /// <summary>Marca y modelo de un equipo, para mostrarlos en la pantalla de estatus.</summary>
        public DataTable GetEquipoMarcaModelo(string imei)
        {
            cn.Open();

            try
            {
                DataTable dt = new DataTable();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandText = "SELECT TOP 1 Marca = Ma.Descripcion, Modelo = Mo.Descripcion " +
                                  "FROM dbo.Equipos E " +
                                  "INNER JOIN dbo.Modelos Mo ON Mo.ID_Modelo = E.ID_Modelo " +
                                  "INNER JOIN dbo.Marcas Ma ON Ma.ID_Marca = Mo.ID_Marca " +
                                  "WHERE E.Imei = @Imei";
                cmd.CommandType = CommandType.Text;
                cmd.Parameters.Add("@Imei", SqlDbType.VarChar, 30).Value = imei;
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) { cn.Close(); }
                throw;
            }
        }
        public DataSet ValidarEliminacionEquipo(string imei)
        {
            var dataSet = new DataSet();

            var query = @"
                SELECT * FROM dbo.Equipos
                WHERE LTRIM(RTRIM(Imei)) = @imei;

                SELECT * FROM dbo.InventarioEquipo
                WHERE LTRIM(RTRIM(IMEI)) = @imei;

                SELECT * FROM dbo.Detalle_Facturas
                WHERE LTRIM(RTRIM(ID_Equipo)) = @imei;

                SELECT * FROM dbo.Equipos_Historico
                WHERE LTRIM(RTRIM(Imei)) = @imei;
            ";

            try
            {
                var connectionWasOpen = cn.State == ConnectionState.Open;
                if (!connectionWasOpen)
                {
                    cn.Open();
                }

                try
                {
                    var conexion = ObtenerMetadatosConexion(cn);
                    dataSet.ExtendedProperties["ServidorConsultado"] = conexion.ServidorConsultado;
                    dataSet.ExtendedProperties["BaseDatosConsultada"] = conexion.BaseDatosConsultada;

                    using (var cmd = new SqlCommand(query, cn))
                    {
                        cmd.Parameters.Add("@imei", SqlDbType.VarChar, 30).Value = imei?.Trim() ?? string.Empty;
                        using (var adapter = new SqlDataAdapter(cmd))
                        {
                            adapter.Fill(dataSet);
                        }
                    }
                }
                finally
                {
                    if (!connectionWasOpen && cn.State == ConnectionState.Open)
                    {
                        cn.Close();
                    }
                }

                var tableNames = new[] { "Equipos", "InventarioEquipo", "Detalle_Facturas", "Equipos_Historico" };
                for (var i = 0; i < dataSet.Tables.Count && i < tableNames.Length; i++)
                {
                    dataSet.Tables[i].TableName = tableNames[i];
                }

                _logger.LogInformation(
                    "ValidarEliminacionEquipo consultó DB {Database}; coincidencias: Equipos={Equipos}, InventarioEquipo={InventarioEquipo}, Detalle_Facturas={DetalleFacturas}, Equipos_Historico={EquiposHistorico}",
                    dataSet.ExtendedProperties["BaseDatosConsultada"],
                    dataSet.Tables.Contains("Equipos") ? dataSet.Tables["Equipos"].Rows.Count : 0,
                    dataSet.Tables.Contains("InventarioEquipo") ? dataSet.Tables["InventarioEquipo"].Rows.Count : 0,
                    dataSet.Tables.Contains("Detalle_Facturas") ? dataSet.Tables["Detalle_Facturas"].Rows.Count : 0,
                    dataSet.Tables.Contains("Equipos_Historico") ? dataSet.Tables["Equipos_Historico"].Rows.Count : 0);

                return dataSet;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public ConsultaSqlConexion ObtenerConexionActualGestionarEquipo()
        {
            using var connection = new SqlConnection(_connectionStrings);
            connection.Open();

            return ObtenerMetadatosConexion(connection);
        }

        private static ConsultaSqlConexion ObtenerMetadatosConexion(SqlConnection connection)
        {
            using var command = new SqlCommand(
                "SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) AS Servidor, DB_NAME() AS BaseDatos;",
                connection);
            using var reader = command.ExecuteReader();

            if (!reader.Read())
            {
                throw new InvalidOperationException("No se pudo obtener la información de la conexión SQL actual.");
            }

            return new ConsultaSqlConexion
            {
                ServidorConsultado = reader["Servidor"] == DBNull.Value
                    ? connection.DataSource
                    : Convert.ToString(reader["Servidor"]),
                BaseDatosConsultada = Convert.ToString(reader["BaseDatos"])
            };
        }

        private const int TimeoutConsultaSqlSegundos = 60;
        private const int TimeoutModificacionSqlSegundos = 30;

        public ConsultaSqlResultado EjecutarConsultaSql(string consulta, int maxFilas)
        {
            var tipoOperacion = ValidarConsultaSqlPermitida(consulta);

            maxFilas = Math.Max(1, Math.Min(maxFilas, 200));
            var resultado = new ConsultaSqlResultado { TipoOperacion = tipoOperacion };

            using var connection = new SqlConnection(_connectionStrings);
            connection.Open();

            var conexionActual = ObtenerMetadatosConexion(connection);
            resultado.ServidorConsultado = conexionActual.ServidorConsultado;
            resultado.BaseDatosConsultada = conexionActual.BaseDatosConsultada;

            if (tipoOperacion == "SELECT")
            {
                using (var limitarFilas = new SqlCommand($"SET NOCOUNT ON; SET ROWCOUNT {maxFilas + 1};", connection))
                {
                    limitarFilas.ExecuteNonQuery();
                }

                try
                {
                    using var command = new SqlCommand(consulta, connection)
                    {
                        CommandType = CommandType.Text,
                        CommandTimeout = TimeoutConsultaSqlSegundos
                    };

                    using var reader = command.ExecuteReader();
                    for (var columna = 0; columna < reader.FieldCount; columna++)
                    {
                        resultado.Columnas.Add(reader.GetName(columna));
                    }

                    while (reader.Read())
                    {
                        if (resultado.Filas.Count >= maxFilas)
                        {
                            resultado.ResultadosLimitados = true;
                            break;
                        }

                        var fila = new List<object>();
                        for (var columna = 0; columna < reader.FieldCount; columna++)
                        {
                            fila.Add(reader.IsDBNull(columna) ? null : reader.GetValue(columna));
                        }
                        resultado.Filas.Add(fila);
                    }
                }
                finally
                {
                    using var restablecerLimite = new SqlCommand("SET ROWCOUNT 0;", connection);
                    restablecerLimite.ExecuteNonQuery();
                }

                resultado.Mensaje = resultado.Filas.Count == 0
                    ? "Consulta ejecutada correctamente. No devolvió filas."
                    : $"Consulta ejecutada correctamente. {resultado.Filas.Count} fila(s) devuelta(s).";
                return resultado;
            }

            using (var transaction = connection.BeginTransaction())
            {
                try
                {
                    var commandText = $@"
                        SET NOCOUNT ON;
                        SET ROWCOUNT 11;
                        {consulta};
                        DECLARE @FilasAfectadas int = @@ROWCOUNT;
                        SET ROWCOUNT 0;
                        SELECT @FilasAfectadas;";

                    using var command = new SqlCommand(commandText, connection, transaction)
                    {
                        CommandType = CommandType.Text,
                        CommandTimeout = TimeoutModificacionSqlSegundos
                    };

                    var filasAfectadas = Convert.ToInt32(command.ExecuteScalar());
                    resultado.FilasAfectadas = filasAfectadas;

                    if (filasAfectadas > 10)
                    {
                        transaction.Rollback();
                        resultado.Mensaje = $"Operación cancelada: afectaría más de 10 filas ({filasAfectadas} o más). No se guardaron cambios.";
                        return resultado;
                    }

                    transaction.Commit();
                    resultado.Mensaje = $"{tipoOperacion} ejecutado correctamente. Filas afectadas: {filasAfectadas}.";
                    return resultado;
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
        }

        private static string ValidarConsultaSqlPermitida(string consulta)
        {
            if (string.IsNullOrWhiteSpace(consulta) || consulta.Length > 10000)
            {
                throw new ArgumentException("La consulta está vacía o excede el máximo de 10,000 caracteres.", nameof(consulta));
            }

            var parser = new TSql160Parser(initialQuotedIdentifiers: true);
            var fragment = parser.Parse(new StringReader(consulta), out IList<ParseError> errores);
            if (errores.Count > 0)
            {
                throw new ArgumentException($"Error de sintaxis SQL: {errores[0].Message}", nameof(consulta));
            }

            if (fragment is not TSqlScript script ||
                script.Batches.Count != 1 ||
                script.Batches[0].Statements.Count != 1)
            {
                throw new ArgumentException("Solo se permite una sentencia SELECT, UPDATE o DELETE por solicitud.", nameof(consulta));
            }

            var statement = script.Batches[0].Statements[0];
            string tipoOperacion;
            if (statement is SelectStatement)
            {
                tipoOperacion = "SELECT";
            }
            else if (statement is UpdateStatement update)
            {
                if (update.UpdateSpecification?.WhereClause == null)
                {
                    throw new ArgumentException("UPDATE requiere una cláusula WHERE para limitar las filas objetivo.", nameof(consulta));
                }
                tipoOperacion = "UPDATE";
            }
            else if (statement is DeleteStatement delete)
            {
                if (delete.DeleteSpecification?.WhereClause == null)
                {
                    throw new ArgumentException("DELETE requiere una cláusula WHERE para limitar las filas objetivo.", nameof(consulta));
                }
                tipoOperacion = "DELETE";
            }
            else
            {
                throw new ArgumentException("Solo se permite una sentencia SELECT, UPDATE o DELETE por solicitud.", nameof(consulta));
            }

            var validator = new ConsultaSqlSoloLecturaVisitor();
            statement.Accept(validator);
            if (validator.ContieneFuncionRestringida)
            {
                throw new ArgumentException("La consulta contiene una operación SQL no permitida.", nameof(consulta));
            }

            var tokens = fragment.ScriptTokenStream;
            for (var i = 0; i < tokens.Count; i++)
            {
                var tokenActual = tokens[i];
                if (tokenActual == null || string.IsNullOrWhiteSpace(tokenActual.Text))
                {
                    continue;
                }

                var tipoToken = tokenActual.TokenType.ToString();
                if (tipoToken.IndexOf("String", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tipoToken.IndexOf("Comment", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                var token = tokenActual.Text.Trim('[', ']', '"');
                if (token.Equals("OPENROWSET", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("OPENQUERY", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("OPENDATASOURCE", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("OPENXML", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("INTO", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("OUTPUT", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("EXEC", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("EXECUTE", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("La consulta contiene una operación SQL no permitida.", nameof(consulta));
                }

            }

            return tipoOperacion;
        }

        private sealed class ConsultaSqlSoloLecturaVisitor : TSqlFragmentVisitor
        {
            public bool ContieneFuncionRestringida { get; private set; }

            public override void ExplicitVisit(FunctionCall node)
            {
                var nombreFuncion = node.FunctionName?.Value;
                if (string.Equals(nombreFuncion, "NEXT VALUE FOR", StringComparison.OrdinalIgnoreCase))
                {
                    ContieneFuncionRestringida = true;
                }
                base.ExplicitVisit(node);
            }

            public override void ExplicitVisit(NextValueForExpression node)
            {
                ContieneFuncionRestringida = true;
                base.ExplicitVisit(node);
            }
        }

        public string Equipo_Delete(string imei, string Usuario)
        {
            try
            {
                using (SqlCommand cmd = new SqlCommand("Equipo_Delete", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.Add("@imei", SqlDbType.VarChar, 30).Value = imei?.Trim() ?? string.Empty;
                    cmd.Parameters.Add("@Usuario", SqlDbType.VarChar, 60).Value = Usuario ?? string.Empty;

                    var mensajeParam = new SqlParameter("@mensaje", SqlDbType.VarChar, 500)
                    {
                        Direction = ParameterDirection.Output
                    };
                    cmd.Parameters.Add(mensajeParam);

                    if (cn.State != ConnectionState.Open)
                    {
                        cn.Open();
                    }

                    cmd.ExecuteNonQuery();
                    var mensaje = Convert.ToString(mensajeParam.Value) ?? string.Empty;

                    if (mensaje.Contains("eliminado correctamente", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            _sync.Ejecutar("Equipo_Delete", cmd.Parameters);
                        }
                        catch (Exception syncException)
                        {
                            _logger.LogError(syncException, "El equipo {Imei} se eliminó en la base principal, pero falló la sincronización.", imei);
                        }
                    }

                    return mensaje;
                }
            }
            catch (Exception ex)
            {
                throw new Exception(
                    $"Error SQL al eliminar el equipo: {ex.GetBaseException().Message}",
                    ex);
            }
            finally
            {
                if (cn.State == ConnectionState.Open)
                {
                    cn.Close();
                }
            }
        }
        public string EliminarRegistrosEquipoDeTabla(string imei, string tabla, string usuario)
        {
            var tablaNormalizada = tabla?.Trim().ToLowerInvariant();
            var nombreTabla = tablaNormalizada switch
            {
                "inventarioequipo" => "InventarioEquipo",
                "detalle_facturas" => "Detalle_Facturas",
                _ => throw new ArgumentException("Solo se permite eliminar de InventarioEquipo o Detalle_Facturas. Equipos_Historico es de solo lectura.", nameof(tabla))
            };

            try
            {
                using var connection = new SqlConnection(_connectionStrings);
                connection.Open();

                if (tablaNormalizada == "inventarioequipo")
                {
                    const string eliminarInventarioSql = "DELETE [dbo].[InventarioEquipo] WHERE IMEI = @imei;";
                    using var deleteInventarioCommand = new SqlCommand(eliminarInventarioSql, connection);
                    deleteInventarioCommand.Parameters.Add("@imei", SqlDbType.VarChar, 30).Value = imei?.Trim() ?? string.Empty;
                    var filasInventarioEliminadas = deleteInventarioCommand.ExecuteNonQuery();
                    return $"SQL: Se eliminaron {filasInventarioEliminadas} registro(s) de dbo.InventarioEquipo.";
                }

                using var transaction = connection.BeginTransaction();

                try
                {
                    const string facturaExistsSql = "SELECT COUNT(1) FROM [dbo].[Detalle_Facturas] WHERE [ID_Equipo] = @imei;";

                    using (var existsCommand = new SqlCommand(facturaExistsSql, connection, transaction))
                    {
                        existsCommand.Parameters.Add("@imei", SqlDbType.VarChar, 30).Value = imei?.Trim() ?? string.Empty;
                        if (Convert.ToInt32(existsCommand.ExecuteScalar()) == 0)
                        {
                            transaction.Commit();
                            return $"SQL: No se encontraron registros para eliminar en dbo.{nombreTabla}.";
                        }
                    }

                    var usuarioHistorico = string.IsNullOrWhiteSpace(usuario)
                        ? "Usuario no identificado"
                        : usuario.Trim();
                    if (usuarioHistorico.Length > 50)
                    {
                        usuarioHistorico = usuarioHistorico.Substring(0, 50);
                    }

                    const string guardarHistoricoSql = @"
                        INSERT INTO [dbo].[Equipos_Historico]
                        (
                            [Imei], [ID_Modelo], [ID_Tecnologia], [ID_Garantia], [ID_Condicion],
                            [ID_Estado_Bloqueo], [ID_Almacen], [ID_Suplidor], [Numero_de_Factura],
                            [Precio_Por_Mayor], [Precio_Detalle], [Costo_Equipo], [Desbloqueado],
                            [Disponible], [Nota_Adicional], [Nota_Historico], [Usuario], [Fecha_registro],
                            [Numero_Invetario], [Numero_Registro], [Usuario_Historico], [Fecha_registro_Historico],
                            [Comision_Detalle], [Comision_Por_Mayor]
                        )
                        SELECT
                            [Imei], [ID_Modelo], [ID_Tecnologia], [ID_Garantia], [ID_Condicion],
                            [ID_Estado_Bloqueo], [ID_Almacen], [ID_Suplidor], [Numero_de_Factura],
                            [Precio_Por_Mayor], [Precio_Detalle], [Costo_Equipo], [Desbloqueado],
                            [Disponible], [Nota_Adicional], @notaHistorico, [Usuario], [Fecha_registro],
                            [Numero_Invetario], [Numero_Registro], @usuarioHistorico, DATEADD(hour, -4, GETDATE()),
                            [Comision_Detalle], [Comision_Por_Mayor]
                        FROM [dbo].[Equipos]
                        WHERE [Imei] = @imei;
                    ";

                    int filasRespaldadas;
                    using (var historyCommand = new SqlCommand(guardarHistoricoSql, connection, transaction))
                    {
                        historyCommand.Parameters.Add("@imei", SqlDbType.VarChar, 30).Value = imei?.Trim() ?? string.Empty;
                        historyCommand.Parameters.Add("@notaHistorico", SqlDbType.VarChar, 500).Value =
                            $"Eliminado por Gestión de Equipos por el usuario {usuarioHistorico}";
                        historyCommand.Parameters.Add("@usuarioHistorico", SqlDbType.VarChar, 50).Value = usuarioHistorico;
                        filasRespaldadas = historyCommand.ExecuteNonQuery();
                    }

                    const string eliminarDetalleFacturaSql = "DELETE FROM [dbo].[Detalle_Facturas] WHERE [ID_Equipo] = @imei;";

                    int filasEliminadas;
                    using (var deleteCommand = new SqlCommand(eliminarDetalleFacturaSql, connection, transaction))
                    {
                        deleteCommand.Parameters.Add("@imei", SqlDbType.VarChar, 30).Value = imei?.Trim() ?? string.Empty;
                        filasEliminadas = deleteCommand.ExecuteNonQuery();
                    }

                    transaction.Commit();

                    var respaldo = filasRespaldadas > 0
                        ? "Respaldo guardado en Equipos_Historico."
                        : "No había un registro en Equipos para respaldar.";
                    return $"SQL: Se eliminaron {filasEliminadas} registro(s) de dbo.{nombreTabla}. {respaldo}";
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
            catch (Exception ex)
            {
                throw new Exception(
                    $"Error al eliminar registros de la tabla {nombreTabla}: {ex.GetBaseException().Message}",
                    ex);
            }
        }
        public String Actualizar_CostoPrecio_Reparacion(ReparacionPendienteUpdateDTO data)
        {
            try
            {
                using (SqlCommand cmd = new SqlCommand("Reparaciones_Pendiente_Update", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    cmd.Parameters.AddWithValue("@ID_Reparacion", data.ID_Reparacion);
                    cmd.Parameters.AddWithValue("@Costo", data.Costo);
                    cmd.Parameters.AddWithValue("@Precio", data.Precio);
                    cmd.Parameters.AddWithValue("@Usuario", data.Usuario);

                    SqlParameter mensajeParam = new SqlParameter("@mensaje", SqlDbType.VarChar, 255)
                    {
                        Direction = ParameterDirection.Output
                    };
                    cmd.Parameters.Add(mensajeParam);
                    cn.Open();
                    cmd.ExecuteNonQuery();

                    return mensajeParam.Value.ToString(); // Retornar el mensaje que devuelve el procedimiento

                }

            }
            catch (Exception)
            {
                throw;
            }
        }
        /// <summary>
        /// Cancela una reparación abierta (Pendiente / En Proceso). El SP es transaccional y valida
        /// estado, factura y prefactura pendiente. Las reparaciones no se replican a la BD espejo.
        /// </summary>
        public DataTable Reparacion_Cancelar(ReparacionCancelar datos)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Reparacion_Cancelar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Reparacion", datos.ID_Reparacion);
                cmd.Parameters.AddWithValue("@Motivo", (object)datos.Motivo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Usuario", (object)datos.Usuario ?? DBNull.Value);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }
        /// <summary>
        /// Cancela una cotización activa y no facturada (queda con Estado 'X'; no se borra).
        /// Las cotizaciones no se replican a la BD espejo.
        /// </summary>
        public DataTable Cotizacion_Cancelar(CotizacionCancelar datos)
        {
            cn.Open();
            try
            {
                using SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Cotizacion_Cancelar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add("@Codigo", SqlDbType.Int).Value = datos.Codigo;
                cmd.Parameters.Add("@Usuario", SqlDbType.VarChar, 50).Value = (object)datos.Usuario ?? DBNull.Value;
                using SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                return dt;
            }
            finally
            {
                if (cn.State == ConnectionState.Open) cn.Close();
            }
        }
        // Retencion de tarjeta del abono. Si falla solo se registra: el abono ya quedo guardado.
        private void CalcularRetencionAbono(Guid idLoteAbono)
        {
            if (idLoteAbono == Guid.Empty) return;
            try
            {
                using (var cnRet = new SqlConnection(_connectionStrings))
                using (var cmdRet = new SqlCommand(
                    "IF OBJECT_ID('dbo.Abono_Calcular_Retencion_Tarjeta','P') IS NOT NULL EXEC dbo.Abono_Calcular_Retencion_Tarjeta @IdLoteAbono", cnRet))
                {
                    cmdRet.Parameters.AddWithValue("@IdLoteAbono", idLoteAbono);
                    cnRet.Open();
                    cmdRet.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo calcular la retencion de tarjeta del abono {IdLoteAbono}", idLoteAbono);
            }
        }
        public string AbonoAfactura(AbonoFacturaParam param, out Guid idLoteAbono)
        {
            try
            {
                // Crear comando SQL
                using (SqlCommand cmd = new SqlCommand("Proc_AbonoFactura", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    // Agregar solo el par�metro de entrada @imei
                    cmd.Parameters.AddWithValue("@IdCliente", param.Id_Cliente);
                    cmd.Parameters.AddWithValue("@Numero_Factura", param.NumeroFactura);
                    cmd.Parameters.AddWithValue("@MontoAbono", param.MontoAbono);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Pagos", param.IdTipoPago);
                    cmd.Parameters.AddWithValue("@Nota", (object)param.Nota ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@Id_Sucursal", param.IdSucursal);
                    cmd.Parameters.AddWithValue("@Usuario", param.Usuario);

                    // Crear el par�metro de salida para el mensaje
                    SqlParameter mensajeParam = new SqlParameter("@mensaje", SqlDbType.VarChar, 255)
                    {
                        Direction = ParameterDirection.Output  // Definir como par�metro de salida
                    };
                    cmd.Parameters.Add(mensajeParam);  // Solo agregar el par�metro de salida

                    SqlParameter idLoteParam = new SqlParameter("@IdLoteAbono", SqlDbType.UniqueIdentifier)
                    {
                        Direction = ParameterDirection.Output
                    };
                    cmd.Parameters.Add(idLoteParam);

                    // Abrir la conexi�n
                    cn.Open();
                    cmd.ExecuteNonQuery();  // Ejecutar el procedimiento almacenado
                    cn.Close();

                    idLoteAbono = idLoteParam.Value is Guid guid ? guid : Guid.Empty;
                    CalcularRetencionAbono(idLoteAbono);

                    return mensajeParam.Value.ToString(); // Retornar el mensaje que devuelve el procedimiento
                }
            }
            catch (Exception ex)
            {
                // Manejo de excepciones
                throw new Exception("Error al intentar eliminar el equipo", ex);
            }
        }
        public string AbonoGeneral(AbonoFacturaParam param, out Guid idLoteAbono)
        {
            try
            {
                // Crear comando SQL
                using (SqlCommand cmd = new SqlCommand("Proc_AbonoPorCliente", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    // Agregar solo el par�metro de entrada @imei
                    cmd.Parameters.AddWithValue("@IdCliente", param.Id_Cliente);
                    cmd.Parameters.AddWithValue("@MontoAbono", param.MontoAbono);
                    cmd.Parameters.AddWithValue("@ID_Tipo_Pagos", param.IdTipoPago);
                    cmd.Parameters.AddWithValue("@Nota", (object)param.Nota ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@Usuario", param.Usuario);

                    // Crear el par�metro de salida para el mensaje
                    SqlParameter mensajeParam = new SqlParameter("@mensaje", SqlDbType.VarChar, 255)
                    {
                        Direction = ParameterDirection.Output  // Definir como par�metro de salida
                    };
                    cmd.Parameters.Add(mensajeParam);  // Solo agregar el par�metro de salida

                    SqlParameter idLoteParam = new SqlParameter("@IdLoteAbono", SqlDbType.UniqueIdentifier)
                    {
                        Direction = ParameterDirection.Output
                    };
                    cmd.Parameters.Add(idLoteParam);

                    // Abrir la conexi�n
                    cn.Open();
                    cmd.ExecuteNonQuery();  // Ejecutar el procedimiento almacenado
                    cn.Close();

                    idLoteAbono = idLoteParam.Value is Guid guid ? guid : Guid.Empty;
                    CalcularRetencionAbono(idLoteAbono);

                    return mensajeParam.Value.ToString(); // Retornar el mensaje que devuelve el procedimiento
                }
            }
            catch (Exception ex)
            {
                // Manejo de excepciones
                throw new Exception("Error al intentar eliminar el equipo", ex);
            }
        }
        public ReciboAbonoGeneralDTO GetReciboAbonoGeneral(Guid idLoteAbono)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_ReciboAbonoGeneral_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@IdLoteAbono", idLoteAbono);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                if (dt.Rows.Count == 0)
                {
                    return null;
                }

                DataRow first = dt.Rows[0];

                var resultado = new ReciboAbonoGeneralDTO
                {
                    NombreCliente   = first["NombreCliente"].ToString(),
                    ApellidoCliente = first["ApellidoCliente"].ToString(),
                    TipoPago        = first["Tipo_Pago"].ToString(),
                    Nota            = first["Nota"].ToString(),
                    Usuario         = first["Usuario"].ToString(),
                    FechaRegistro   = first["Fecha_registro"] == DBNull.Value ? DateTime.Now : Convert.ToDateTime(first["Fecha_registro"])
                };

                foreach (DataRow row in dt.Rows)
                {
                    var totalAbono = row["Total_Abono"] == DBNull.Value ? 0 : Convert.ToDecimal(row["Total_Abono"]);

                    resultado.Facturas.Add(new DetalleAbonoFacturaDTO
                    {
                        NumeroFactura = row["Numero_factura"] == DBNull.Value ? "" : row["Numero_factura"].ToString(),
                        TotalFactura  = row["Total_Factura"] == DBNull.Value ? 0 : Convert.ToDecimal(row["Total_Factura"]),
                        TotalAbono    = totalAbono,
                        Pendiente     = row["Pendiente"] == DBNull.Value ? 0 : Convert.ToDecimal(row["Pendiente"]),
                        Saldada       = row["Saldada"] != DBNull.Value && Convert.ToInt32(row["Saldada"]) == 1,
                        TipoFactura   = row["Tipo_Factura"].ToString()
                    });

                    resultado.TotalAbonado += totalAbono;
                }

                return resultado;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public void ModificarEquipo(Equipo_return_Imei equipo)
        {
            cn.Open();

            try
            {
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandText = "Equipo_Actualiza_Estado_y_precio";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", equipo.Imei);
                cmd.Parameters.AddWithValue("@Id_Condicion", equipo.CondicionId);
                cmd.Parameters.AddWithValue("@Costo_Equipo", equipo.CostoEquipo);
                cmd.Parameters.AddWithValue("@Precio_Por_Mayor", equipo.PrecioPorMayor);
                cmd.Parameters.AddWithValue("@Precio_Detalle", equipo.PrecioDetalle);
                cmd.Parameters.AddWithValue("@Usuario",equipo.Usuario);
                cmd.Parameters.AddWithValue("@Comision_Detalle", equipo.ComisionDetalle);
                cmd.Parameters.AddWithValue("@Comision_Por_Mayor", equipo.ComisionMayor);
                cmd.Parameters.AddWithValue("@Id_estado_Bloqueo", equipo.EstadoBloqueoId);
                cmd.ExecuteNonQuery();
                cn.Close();
                _sync.Ejecutar("Equipo_Actualiza_Estado_y_precio", cmd.Parameters);
            }
            catch (Exception)
            {
                throw;
            }
        }

        public void InsertarEquipoRecibido(EquipoRecepcion equipo)
        {
            cn.Open();

            try
            {
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandText = "Recepcion_Equipos_Insert";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Nombres", equipo.Nombres);
                cmd.Parameters.AddWithValue("@Apellidos", equipo.Apellidos);
                cmd.Parameters.AddWithValue("@Cedula", equipo.Cedula);
                cmd.Parameters.AddWithValue("@Telefono", equipo.Telefono);
                cmd.Parameters.AddWithValue("@Imei_Entrada", equipo.ImeiEntrada);
                cmd.Parameters.AddWithValue("@Precio_Imei_Entra", equipo.PrecioImeiEntra);
                cmd.Parameters.AddWithValue("@ID_Modelo", equipo.IDModelo);
                cmd.Parameters.AddWithValue("@ID_Condicion", equipo.IDCondicion);
                cmd.Parameters.AddWithValue("@Imei_Sale", equipo.ImeiSale);
                cmd.Parameters.AddWithValue("@Nota", equipo.Nota);
                cmd.Parameters.AddWithValue("@Usuario", equipo.Usuario);
                cmd.ExecuteNonQuery();
                cn.Close();
            }
            catch (Exception)
            {
                throw;
            }
        }

        public void EquipoEstadoActualiza(EquipoEstadoUpdate dataActualizar)
        {
            cn.Open();

            try
            {
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandText = "Equipos_Actualiza_Disponible";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", dataActualizar.Imei);
                cmd.Parameters.AddWithValue("@Disponible", dataActualizar.Disponible);
                cmd.Parameters.AddWithValue("@Nota_Adicional", dataActualizar.NotaAdicional);
                cmd.Parameters.AddWithValue("@Usuario",dataActualizar.Usuario) ;
                cmd.ExecuteNonQuery();
                cn.Close();
                _sync.Ejecutar("Equipos_Actualiza_Disponible", cmd.Parameters);
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable Marca_Insert(Marcas Marca)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Marcas_Insert";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Descripcion", Marca.descripcion);
                cmd.Parameters.AddWithValue("@Usuario", Marca.Usuario);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                // El espejo debe guardar la marca con el MISMO ID (cada base genera el suyo y se desfasaban)
                if (dt.Rows.Count > 0 && dt.Columns.Contains("ID_Marca") && dt.Rows[0]["ID_Marca"] != DBNull.Value)
                    cmd.Parameters.AddWithValue("@ID_Marca", Convert.ToInt32(dt.Rows[0]["ID_Marca"]));

                _sync.Ejecutar("Marcas_Insert", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Grupo_Insert(Grupos Grupo)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Grupos_Insert";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Descripcion", Grupo.Descripcion);
                cmd.Parameters.AddWithValue("@Usuario", Grupo.Usuario);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable GetGrupos_Combo()
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Grupos_Consulta_Combo";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Modelo_Insert(Modelos Modelo)
        {
            cn.Open();
            try
            {
                _logger.LogInformation("[Modelo_Insert] Insertando modelo: Marca={Marca}, Desc={Desc}, Estado={Estado}, Usuario={Usuario}",
                    Modelo.ID_Marca, Modelo.Descripcion, Modelo.Estado, Modelo.Usuario);

                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Modelos_Insert";
                cmd.CommandType = System.Data.CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Marca", Modelo.ID_Marca);
                cmd.Parameters.AddWithValue("@Descripcion", Modelo.Descripcion);
                cmd.Parameters.AddWithValue("@Estado", Modelo.Estado ?? "A");
                cmd.Parameters.AddWithValue("@Usuario", Modelo.Usuario);
                cmd.Parameters.AddWithValue("@ID_Grupo", Modelo.ID_Grupo > 0 ? (object)Modelo.ID_Grupo : 1);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                _logger.LogInformation("[Modelo_Insert] Modelo insertado en A exitosamente. Filas retornadas: {Rows}", dt.Rows.Count);
                _logger.LogInformation("[Modelo_Insert] Iniciando sync a BD espejo...");

                // El espejo debe guardar el modelo con el MISMO ID (cada base genera el suyo y se desfasaban);
                // si el modelo ya existia, se envia igual su ID para que el espejo lo alinee
                if (dt.Rows.Count > 0 && dt.Columns.Contains("ID_Modelo") && dt.Rows[0]["ID_Modelo"] != DBNull.Value)
                    cmd.Parameters.AddWithValue("@ID_Modelo", Convert.ToInt32(dt.Rows[0]["ID_Modelo"]));

                _sync.Ejecutar("Modelos_Insert", cmd.Parameters);

                _logger.LogInformation("[Modelo_Insert] Sync completado.");
                return dt;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Modelo_Insert] Error al insertar modelo");
                throw;
            }
        }

        public List<FacturaReporte> ObtenerFacturaReporte(int codigoFactura, int sucursal)
        {
            using var cn = new SqlConnection(_connectionStrings);
            using var cmd = new SqlCommand("SP_Reporte_Factura", cn);
            cmd.CommandType = CommandType.StoredProcedure;

            SqlDataAdapter da = new SqlDataAdapter(cmd);
            //cmd.CommandType = CommandType.StoredProcedure;
            //cmd.CommandText = "facturas_Insert";

            cmd.Parameters.AddWithValue("@Cod_Factura", codigoFactura);
            cmd.Parameters.AddWithValue("@sucursal", sucursal);
            cn.Open();

            var dt = new DataTable();
            da.Fill(dt);
            cn.Close();

            return BindList<FacturaReporte>(dt);
        }

        // Rendimiento (Tarea 4.2): asincrono de punta a punta; conexion local que siempre se cierra.
        public Task<DataTable> GetUtilidadesAsync(int? sucursal, DateTime FI, DateTime FF, int? vendedor = null)
        {
            if (sucursal == 4)
            {
                sucursal = null;
            }
            return ConsultarSpAsync("Ver_Utilidades_Precio_Detalle", p =>
            {
                // Igual que antes: con sucursal null el parametro no se envia y el SP usa su valor por defecto
                p.AddWithValue("@Sucursal", sucursal);
                p.AddWithValue("@Fecha_Inicio", FI);
                p.AddWithValue("@Fecha_Final", FF);
                // Vendedor: Todos (vacio o 0) va como NULL y el SP da el mismo resultado que antes
                p.AddWithValue("@Vendedor", vendedor.HasValue && vendedor.Value > 0 ? vendedor.Value : (object)DBNull.Value);
            });
        }

        // Rendimiento (Tarea 4.2): asincrono de punta a punta; conexion local que siempre se cierra.
        public Task<DataTable> GetDetalleAbonosUtilidadesAsync(int? sucursal, DateTime FI, DateTime FF, int? vendedor = null)
        {
            if (sucursal == 4)
            {
                sucursal = null;
            }
            return ConsultarSpAsync("dbo.Ver_Utilidades_Abonos_Credito_Detalle", p =>
            {
                p.AddWithValue("@Sucursal", sucursal ?? (object)DBNull.Value);
                p.AddWithValue("@Fecha_Inicio", FI);
                p.AddWithValue("@Fecha_Final", FF);
                // Vendedor: Todos (vacio o 0) va como NULL y el SP da el mismo resultado que antes
                p.AddWithValue("@Vendedor", vendedor.HasValue && vendedor.Value > 0 ? vendedor.Value : (object)DBNull.Value);
            });
        }

        public DataTable PostEquipoTransferencia(EquipoTransferencia tranferencia)
        {
            try
            {
                cn.Open();


                DataTable dt = new DataTable();
                SqlCommand cmd = new SqlCommand("Proc_Equipo_Transferencia_Trans_Guarda", cn);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandType = CommandType.StoredProcedure;

                cmd.Parameters.AddWithValue("@Id_Transferencia", tranferencia.id);
                cmd.Parameters.AddWithValue("@Imei", tranferencia.Imei);
                cmd.Parameters.AddWithValue("@Almacen_Salida", tranferencia.AlmacenSalida);
                cmd.Parameters.AddWithValue("@Almacen_Destino", tranferencia.AlmacenDestino);
                cmd.Parameters.AddWithValue("@Modelo", tranferencia.Modelo);
                cmd.Parameters.AddWithValue("@Cantidad_Equipos", tranferencia.CantidadEquipos);
                cmd.Parameters.AddWithValue("@Usuario", tranferencia.Usuario);

                da.Fill(dt);
                cn.Close();
                _sync.Ejecutar("Proc_Equipo_Transferencia_Trans_Guarda", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public DataTable Reparaciones_Insert(ReparacionesInsert Reparaciones)
        {
            DataTable dt = new DataTable();
            try
            {
                if (cn.State != ConnectionState.Open)
                    cn.Open();

                using (var cmd = new SqlCommand("Proc_Reparaciones_Insert", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Imei", Reparaciones.IMEI);
                    cmd.Parameters.AddWithValue("@ID_Cliente", Reparaciones.ID_Cliente);
                    cmd.Parameters.AddWithValue("@Detalle_Reparacion", Reparaciones.Detalle_Reparacion);
                    cmd.Parameters.AddWithValue("@Observaciones", Reparaciones.Observaciones);
                    cmd.Parameters.AddWithValue("@Costo", Reparaciones.Costo);
                    cmd.Parameters.AddWithValue("@Precio", Reparaciones.Precio);
                    cmd.Parameters.AddWithValue("@Fecha_Entrega", DateTime.Now);
                    cmd.Parameters.AddWithValue("@modelo", Reparaciones.ID_Modelo);
                    cmd.Parameters.AddWithValue("@Usuario", Reparaciones.Usuario);

                    using (var da = new SqlDataAdapter(cmd))
                    {
                        da.Fill(dt);
                    }
                }
            }
            catch
            {
                throw;
            }
            finally
            {
                if (cn.State == ConnectionState.Open)
                    cn.Close();
            }
            return dt;
        }

        public DataTable GetReparacionesLista(ReparacionConsultaFiltro Filtros)
        {
            cn.Open();

            try
            {
                DataTable dt = new DataTable();
                SqlCommand cmd = cn.CreateCommand();
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                cmd.CommandText = "Reparaciones_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Reparacion", Filtros.ID_Reparacion);
                cmd.Parameters.AddWithValue("@Criterio", Filtros.Criterio ?? "");
                cmd.Parameters.AddWithValue("@Estatus", Filtros.Estatus);
                cmd.Parameters.AddWithValue("@FechaInicio", (object)Filtros.FechaInicio ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@FechaFinal", (object)Filtros.FechaFinal ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@PageIndex", Filtros.PageIndex);
                cmd.Parameters.AddWithValue("@PageSize", Filtros.PageSize);
                da.Fill(dt);
                cn.Close();
                return dt;

            }
            catch (Exception)
            {
                throw;
            }
        }

        public ReparacionReporteDTO ObtenerReparacionReporte(int idReparacion)
        {
            using var cn = new SqlConnection(_connectionStrings);
            ReparacionReporteDTO reparacion = null;

            cn.Open();
            using (var cmd = new SqlCommand("SP_Reporte_Reparacion", cn))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@IdReparacion", idReparacion);

                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    reparacion = new ReparacionReporteDTO
                    {
                        IdReparacion = reader.GetInt64(reader.GetOrdinal("ID_Reparacion")),
                        Imei = reader.IsDBNull(reader.GetOrdinal("Imei")) ? null : reader.GetString(reader.GetOrdinal("Imei")),
                        NombreCliente = reader.GetString(reader.GetOrdinal("NombreCliente")),
                        ApellidoCliente = reader.GetString(reader.GetOrdinal("ApellidoCliente")),
                        Detalle_Reparacion = reader.GetString(reader.GetOrdinal("Detalle_Reparacion")),
                        Observaciones = reader.GetString(reader.GetOrdinal("Observaciones")),
                        Total = reader.GetDecimal(reader.GetOrdinal("Costo")),
                        Precio = reader.GetDecimal(reader.GetOrdinal("Precio")),
                        Fecha_Entrega = reader.GetDateTime(reader.GetOrdinal("Fecha_Entrega")),
                        Usuario = reader.GetString(reader.GetOrdinal("Usuario")),
                        Modelo = reader.GetString(reader.GetOrdinal("Modelo"))
                    };
                }
            }

            if (reparacion == null) return null;

            // Si la reparación fue cancelada, el recibo debe decirlo (SP_Reporte_Reparacion no devuelve el estatus)
            using (var cmdCancelacion = new SqlCommand(@"
                SELECT ET.Descripcion_Estado_Taller, R.Motivo_Cancelacion, R.Usuario_Cancelacion, R.Fecha_Cancelacion
                  FROM dbo.Reparaciones R
                  INNER JOIN dbo.Estados_Taller_Cata ET ON ET.ID_Estado_Taller = R.ID_Estado_Taller
                 WHERE R.ID_Reparacion = @IdReparacion", cn))
            {
                cmdCancelacion.Parameters.AddWithValue("@IdReparacion", idReparacion);
                using var readerCancelacion = cmdCancelacion.ExecuteReader();
                if (readerCancelacion.Read())
                {
                    var estatus = readerCancelacion.IsDBNull(0) ? "" : readerCancelacion.GetString(0);
                    reparacion.Cancelada = string.Equals(estatus.Trim(), "Cancelado", StringComparison.OrdinalIgnoreCase);
                    if (reparacion.Cancelada)
                    {
                        reparacion.MotivoCancelacion = readerCancelacion.IsDBNull(1) ? null : readerCancelacion.GetString(1);
                        reparacion.UsuarioCancelacion = readerCancelacion.IsDBNull(2) ? null : readerCancelacion.GetString(2);
                        reparacion.FechaCancelacion = readerCancelacion.IsDBNull(3) ? (DateTime?)null : readerCancelacion.GetDateTime(3);
                    }
                }
            }

            return reparacion;
        }

        public DataTable GetPreFacturasConsulta(PreFacturaFiltro filtro)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "PreFacturas_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Estado", (object)filtro.Estado ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Sucursal", (object)filtro.ID_Sucursal ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Cliente", (object)filtro.ID_Cliente ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Criterio", (object)filtro.Criterio ?? DBNull.Value);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable GetPreDetalleFacturaConsulta(int numeroPreFactura, string literal = null)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "PreDetalle_Factura_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_PreFactura", numeroPreFactura);
                if (!string.IsNullOrEmpty(literal)) cmd.Parameters.AddWithValue("@Literal", literal);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable InsertarPreDetalleFactura(PreDetalleFactura detalle)
        {
            // La prefactura termina en factura: tampoco admite articulos libres de cotizacion
            ArticuloLibre.RechazarEnFactura(detalle == null ? null : new[] { detalle.ID_Tipo });
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "PreDetalle_Factura_Insert";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_PreFactura", detalle.Numero_PreFactura);
                cmd.Parameters.AddWithValue("@ID_Equipo", detalle.ID_Equipo);
                cmd.Parameters.AddWithValue("@Descripcion", detalle.Descripcion ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Tipo", detalle.ID_Tipo);
                cmd.Parameters.AddWithValue("@ID_Garantia", detalle.ID_Garantia);
                cmd.Parameters.AddWithValue("@cantidad", detalle.cantidad ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@precio", detalle.precio ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@SubTotal", detalle.SubTotal);
                cmd.Parameters.AddWithValue("@Descuento", detalle.Descuento ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Itbis", detalle.Itbis ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Total", detalle.Total);
                cmd.Parameters.AddWithValue("@Usuario", detalle.Usuario);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        private const string SqlDisponibilidad = "UPDATE Equipos SET Disponible = @Disponible, Nota_Adicional = 'inverso' WHERE IMEI = @IMEI";

        /// <summary>
        /// Marca los equipos como disponibles / no disponibles en la BD espejo, en una sola conexión y una
        /// transacción (antes era una conexión por equipo). Los fallos quedan en el log con [SYNC-FALLO].
        /// </summary>
        private bool SincronizarDisponibilidad(IEnumerable<string> imeis, bool disponible) =>
            SincronizarDisponibilidad(imeis
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .Distinct()
                .Select(i => (i, disponible))
                .ToList());

        /// <summary>
        /// Copia al espejo el estado REAL de cada equipo en esta base (lo que dejó el SP), en lugar de escribir un
        /// 'S' o 'N' fijo a ciegas. Así el espejo queda igual a la base de trabajo aunque el SP haya dejado un estado
        /// distinto del esperado (por ejemplo, un equipo revendido). Si no se puede leer el estado local, se usa el
        /// valor esperado (comportamiento anterior).
        /// </summary>
        private bool SincronizarDisponibilidad(List<(string Imei, bool DisponibleEsperado)> equipos)
        {
            if (equipos.Count == 0) return true;

            var reales = LeerDisponibilidadLocal(equipos.Select(e => e.Imei).ToList());

            var consultas = equipos
                .Select(e =>
                {
                    bool disponible = reales.TryGetValue(e.Imei, out var real) ? real == "S" : e.DisponibleEsperado;
                    if (reales.TryGetValue(e.Imei, out var r) && (r == "S") != e.DisponibleEsperado)
                        _logger.LogWarning("[Sync] El equipo {Imei} quedo '{Real}' en la base de trabajo (se esperaba '{Esperado}'); se copia el estado real al espejo",
                            e.Imei, r, e.DisponibleEsperado ? "S" : "N");
                    return (SqlDisponibilidad, new[] { new SqlParameter("@IMEI", e.Imei), new SqlParameter("@Disponible", disponible ? "S" : "N") });
                })
                .ToList();

            return _sync.EjecutarQueries(consultas);
        }

        private Dictionary<string, string> LeerDisponibilidadLocal(List<string> imeis)
        {
            var resultado = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var conexion = new SqlConnection(_connectionStrings);
                conexion.Open();
                // En bloques para no pasar del limite de parametros de SQL Server
                foreach (var bloque in imeis.Chunk(500))
                {
                    using var cmdLeer = new SqlCommand { Connection = conexion };
                    var nombres = new List<string>();
                    for (int i = 0; i < bloque.Length; i++)
                    {
                        nombres.Add("@p" + i);
                        cmdLeer.Parameters.AddWithValue("@p" + i, bloque[i]);
                    }
                    cmdLeer.CommandText = $"SELECT Imei, Disponible FROM Equipos WHERE Imei IN ({string.Join(",", nombres)})";
                    using var lector = cmdLeer.ExecuteReader();
                    while (lector.Read())
                        resultado[Convert.ToString(lector["Imei"]).Trim()] = Convert.ToString(lector["Disponible"]).Trim().ToUpperInvariant();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[Sync] No se pudo leer el estado real de los equipos; se usa el valor esperado");
                resultado.Clear();
            }
            return resultado;
        }

        /// <summary>
        /// Replica a la base par la DIFERENCIA de cantidad de accesorios (no la cantidad absoluta, porque principal y espejo
        /// venden en paralelo). Un solo lote idempotente: la nota unica evita que un reintento sume dos veces.
        /// Nunca lanza: un fallo queda en el log con [SYNC-FALLO] y no afecta la operacion principal.
        /// </summary>
        private bool SincronizarCantidadAccesorios(IEnumerable<(long IdAccesorio, int Delta)> cambios, string motivo, string documento, string usuario)
        {
            List<(long Id, int Delta)> lista = new();
            try
            {
                lista = cambios
                    .GroupBy(c => c.IdAccesorio)
                    .Select(g => (Id: g.Key, Delta: g.Sum(x => x.Delta)))
                    .Where(x => x.Delta != 0)
                    .ToList();
                if (lista.Count == 0) return true;

                var nota = "Replica desde la base par " + Guid.NewGuid().ToString("N");
                var parametros = new List<SqlParameter>
                {
                    new SqlParameter("@nota", SqlDbType.VarChar, 250) { Value = nota },
                    new SqlParameter("@motivo", SqlDbType.NVarChar, 30) { Value = (object)motivo ?? DBNull.Value },
                    new SqlParameter("@documento", SqlDbType.NVarChar, 50) { Value = (object)documento ?? DBNull.Value },
                    new SqlParameter("@usuario", SqlDbType.NVarChar, 60) { Value = (object)usuario ?? DBNull.Value },
                    new SqlParameter("@esperados", SqlDbType.Int) { Value = lista.Count },
                };
                for (int i = 0; i < lista.Count; i++)
                {
                    parametros.Add(new SqlParameter("@id" + i, SqlDbType.BigInt) { Value = lista[i].Id });
                    parametros.Add(new SqlParameter("@d" + i, SqlDbType.Int) { Value = lista[i].Delta });
                }
                var valores = string.Join(", ", lista.Select((_, i) => $"(@id{i}, @d{i})"));

                var sql = $@"
IF EXISTS (SELECT 1 FROM dbo.Accesorio_Movimiento WHERE Fecha >= DATEADD(DAY, -1, DATEADD(HOUR, -4, GETDATE())) AND Nota = @nota) RETURN;
EXEC sp_set_session_context N'mov_motivo', @motivo;
EXEC sp_set_session_context N'mov_documento', @documento;
EXEC sp_set_session_context N'mov_usuario', @usuario;
EXEC sp_set_session_context N'mov_nota', @nota;
UPDATE A SET Cantidad = ISNULL(A.Cantidad, 0) + V.Delta
  FROM dbo.Accesorios A
  JOIN (VALUES {valores}) V(Id, Delta) ON V.Id = A.ID_Accesorio;
IF @@ROWCOUNT <> @esperados THROW 50995, 'Accesorio inexistente en la base par', 1;
EXEC sp_set_session_context N'mov_motivo', NULL;
EXEC sp_set_session_context N'mov_documento', NULL;
EXEC sp_set_session_context N'mov_usuario', NULL;
EXEC sp_set_session_context N'mov_nota', NULL;";

                bool ok = _sync.EjecutarQueries(new List<(string Sql, SqlParameter[] Parametros)> { (sql, parametros.ToArray()) });
                if (!ok)
                    _logger.LogError("[SYNC-FALLO] No se replicaron los accesorios a la base par. Motivo {Motivo}, documento {Documento}: {Cambios}",
                        motivo, documento, string.Join(", ", lista.Select(x => $"{x.Id}:{x.Delta}")));
                return ok;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[SYNC-FALLO] Error replicando accesorios a la base par. Motivo {Motivo}, documento {Documento}: {Cambios}",
                    motivo, documento, string.Join(", ", lista.Select(x => $"{x.Id}:{x.Delta}")));
                return false;
            }
        }

        public object ProcesarPreFactura(int numeroPreFactura, string usuarioProcesamiento)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Procesar_PreFactura";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_PreFactura", numeroPreFactura);
                cmd.Parameters.AddWithValue("@Usuario_Procesamiento", usuarioProcesamiento);
                var nuevoNumeroFacturaParam = new SqlParameter("@Nuevo_Numero_Factura", SqlDbType.Int)
                {
                    Direction = ParameterDirection.Output
                };
                cmd.Parameters.Add(nuevoNumeroFacturaParam);
                var mensajeParam = new SqlParameter("@Mensaje", SqlDbType.NVarChar, 200)
                {
                    Direction = ParameterDirection.Output
                };
                cmd.Parameters.Add(mensajeParam);

                // Sync: leer IMEIs con conexión separada ANTES de ejecutar el SP
                var imeisSync = new List<string>();
                try
                {
                    using (var cnSync = new SqlConnection(_connectionStrings))
                    {
                        cnSync.Open();
                        using (var cmdImeis = new SqlCommand(
                            "SELECT ID_Equipo FROM PreDetalle_Facturas WHERE Numero_PreFactura = @nPre AND ID_Tipo = 1 AND Estado = 'P'", cnSync))
                        {
                            cmdImeis.Parameters.AddWithValue("@nPre", numeroPreFactura);
                            using (var reader = cmdImeis.ExecuteReader())
                            {
                                while (reader.Read())
                                    imeisSync.Add(reader["ID_Equipo"].ToString());
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    // Sin esta lista los equipos no se marcan como vendidos en el espejo: dejar constancia
                    _logger.LogError(ex, "[SYNC-FALLO] No se pudieron leer los IMEIs de la prefactura {Prefactura} para el espejo", numeroPreFactura);
                }

                // Sync: accesorios de la prefactura (sumados por accesorio) y su literal, ANTES del SP (despues la prefactura ya no esta en 'P')
                var accesoriosSync = new List<(long IdAccesorio, int Delta)>();
                string literalPre = null;
                try
                {
                    using (var cnSyncAcc = new SqlConnection(_connectionStrings))
                    {
                        cnSyncAcc.Open();
                        using (var cmdAcc = new SqlCommand(
                            "SELECT ID_Equipo, SUM(cantidad) AS Cantidad FROM PreDetalle_Facturas WHERE Numero_PreFactura = @nPre AND ID_Tipo = 2 AND Estado = 'P' GROUP BY ID_Equipo", cnSyncAcc))
                        {
                            cmdAcc.Parameters.AddWithValue("@nPre", numeroPreFactura);
                            using var readerAcc = cmdAcc.ExecuteReader();
                            while (readerAcc.Read())
                                if (long.TryParse(Convert.ToString(readerAcc["ID_Equipo"])?.Trim(), out var idAcc))
                                    accesoriosSync.Add((idAcc, -Convert.ToInt32(readerAcc["Cantidad"])));
                        }
                        if (accesoriosSync.Count > 0)
                        {
                            using var cmdLit = new SqlCommand(
                                "SELECT TOP 1 Literal FROM PreFacturas WHERE Numero_PreFactura = @nPre AND Estado = 'P'", cnSyncAcc);
                            cmdLit.Parameters.AddWithValue("@nPre", numeroPreFactura);
                            literalPre = Convert.ToString(cmdLit.ExecuteScalar());
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[SYNC-FALLO] No se pudieron leer los accesorios de la prefactura {Prefactura} para la base par", numeroPreFactura);
                    accesoriosSync.Clear();
                }

                cmd.ExecuteNonQuery();

                // Sync: marcar equipos como no disponibles en BD espejo (un solo lote, todo o nada)
                int nuevoNumero = nuevoNumeroFacturaParam.Value != DBNull.Value ? (int)nuevoNumeroFacturaParam.Value : 0;
                if (nuevoNumero > 0 && accesoriosSync.Count > 0)
                    SincronizarCantidadAccesorios(accesoriosSync, "VENTA_PF", literalPre + nuevoNumero, usuarioProcesamiento);
                if (nuevoNumero > 0 && imeisSync.Count > 0)
                {
                    try
                    {
                        SincronizarDisponibilidad(imeisSync, disponible: false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "[SYNC-FALLO] Error sincronizando la prefactura {Prefactura} (factura {Factura}) con el espejo", numeroPreFactura, nuevoNumero);
                    }
                }

                cn.Close();
                return new {
                    Cod_Factura = nuevoNumeroFacturaParam.Value,
                    Mensaje = mensajeParam.Value
                };
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable AnularPreFactura(int numeroPreFactura, string literal, string usuario, string motivo)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "PreFacturas_Anular";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_PreFactura", numeroPreFactura);
                cmd.Parameters.AddWithValue("@Usuario_Anulacion", usuario);
                if (!string.IsNullOrEmpty(literal)) cmd.Parameters.AddWithValue("@Literal", literal);
                cmd.Parameters.Add("@Motivo", SqlDbType.VarChar, 500).Value = (object)motivo ?? DBNull.Value;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable ActualizarTipoPagoPreFactura(int numeroPreFactura, int idTipoPagos)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = @"
                    UPDATE PreFacturas
                    SET ID_Tipo_Pagos = @ID_Tipo_Pagos
                    WHERE Numero_PreFactura = @Numero_PreFactura;

                    SELECT * FROM PreFacturas
                    WHERE Numero_PreFactura = @Numero_PreFactura;
                ";
                cmd.CommandType = CommandType.Text;
                cmd.Parameters.AddWithValue("@Numero_PreFactura", numeroPreFactura);
                cmd.Parameters.AddWithValue("@ID_Tipo_Pagos", idTipoPagos);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public DataTable InsertarPreFactura(PreFactura prefactura)
        {
            cn.Open();
            try
            {
                if (int.TryParse(prefactura.NFCTipoNumero, out var tipoPre))
                    ValidarComprobanteActivo(cn, tipoPre);
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "PreFacturas_Insert";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_PreFactura", prefactura.Numero_PreFactura);
                cmd.Parameters.AddWithValue("@ID_Cliente", prefactura.ID_Cliente);
                cmd.Parameters.AddWithValue("@ID_Tipo_Factura", prefactura.ID_Tipo_Factura);
                cmd.Parameters.AddWithValue("@ID_Vendedor", prefactura.ID_Vendedor ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Tipo_Pagos", prefactura.ID_Tipo_Pagos ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@SubTotal", prefactura.SubTotal);
                cmd.Parameters.AddWithValue("@Descuento", prefactura.Descuento ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Itbis", prefactura.Itbis ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Abono", prefactura.Abono ?? 0m);
                cmd.Parameters.AddWithValue("@Tiempo_Credito", prefactura.Tiempo_Credito ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Total", prefactura.Total);
                cmd.Parameters.AddWithValue("@Cantidad_Articulos", prefactura.Cantidad_Articulos);
                cmd.Parameters.AddWithValue("@Nota", prefactura.Nota ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Estado", prefactura.Estado ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Usuario", prefactura.Usuario ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Sucursal", prefactura.ID_Sucursal);
                cmd.Parameters.AddWithValue("@NFCTipoNumero", prefactura.NFCTipoNumero ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@NFCFISCAL", prefactura.NFCFISCAL ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@NCF_NUMERO", prefactura.NCF_NUMERO ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@RNC", prefactura.RNC ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Literal", prefactura.Literal ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Cotizacion_Numero", prefactura.Cotizacion_Numero);
                cmd.Parameters.AddWithValue("@ID_Garantia", prefactura.ID_Garantia ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Fecha_Registro", prefactura.Fecha_Registro ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Fecha_Procesamiento", prefactura.Fecha_Procesamiento ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("@Usuario_Procesamiento", prefactura.Usuario_Procesamiento ?? (object)DBNull.Value);
                // Solo se envía si hay valor: así las prefacturas sin abono funcionan aunque el script SQL aún no se haya ejecutado
                if (prefactura.ID_Tipo_Pagos_Abono.HasValue)
                    cmd.Parameters.AddWithValue("@ID_Tipo_Pagos_Abono", prefactura.ID_Tipo_Pagos_Abono.Value);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                throw;
            }
        }

        public object RebajarItemPreFactura(int numeroPreFactura, string idEquipo)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "PreDetalle_Factura_Eliminar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Numero_PreFactura", numeroPreFactura);
                cmd.Parameters.AddWithValue("@ID_Equipo", idEquipo);
                var mensajeParam = new SqlParameter("@Mensaje", SqlDbType.NVarChar, 200)
                {
                    Direction = ParameterDirection.Output
                };
                cmd.Parameters.Add(mensajeParam);
                cmd.ExecuteNonQuery();
                cn.Close();
                return new { Mensaje = mensajeParam.Value };
            }
            catch (Exception)
            {
                throw;
            }
        }

        public void PostDetallesPagoFactura(int numeroFactura, List<DetallePagoDTO> detallesPagos, string tipoDocumento)
        {
            using var connection = new SqlConnection(_connectionStrings);
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                using (var deleteCommand = new SqlCommand(
                    "DELETE FROM DetallesPagos_Factura WHERE Numero_Factura = @Numero_Factura AND Tipo_Documento = @Tipo_Documento",
                    connection,
                    transaction))
                {
                    deleteCommand.Parameters.AddWithValue("@Numero_Factura", numeroFactura);
                    deleteCommand.Parameters.AddWithValue("@Tipo_Documento", tipoDocumento);
                    deleteCommand.ExecuteNonQuery();
                }

                using var command = new SqlCommand("InsertDetallesPagoFactura", connection, transaction)
                {
                    CommandType = CommandType.StoredProcedure
                };

                foreach (var item in detallesPagos)
                {
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("@Numero_Factura", numeroFactura);
                    command.Parameters.AddWithValue("@ID_Tipo_Pago", item.ID_Tipo_Pago);
                    command.Parameters.AddWithValue("@Monto_Pago", item.Monto_Pago);
                    command.Parameters.AddWithValue("@Numero_Referencia", item.Numero_Referencia ?? "");
                    command.Parameters.AddWithValue("@Observacion", item.Observacion ?? "");
                    command.Parameters.AddWithValue("@Tipo_Documento", tipoDocumento);
                    command.ExecuteNonQuery();
                }

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public List<DetallePagoDTO> GetDetallesPagoFactura(int numeroFactura, string tipoDocumento)
        {
            var lista = new List<DetallePagoDTO>();

            using var connection = new SqlConnection(_connectionStrings);
            using var cmd = new SqlCommand("GetDetallesPagoFactura", connection);
            cmd.CommandType = CommandType.StoredProcedure;

            cmd.Parameters.AddWithValue("@NumeroFactura", numeroFactura);
            cmd.Parameters.AddWithValue("@Tipo_Documento", tipoDocumento);

            connection.Open();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                lista.Add(new DetallePagoDTO
                {
                    ID_Tipo_Pago = reader.GetInt32(reader.GetOrdinal("ID_Tipo_Pago")),
                    Descripcion_Tipo_Pago = reader["Descripcion_Tipo_Pagos"]?.ToString(),
                    Monto_Pago = reader.GetDecimal(reader.GetOrdinal("Monto_Pago")),
                    Numero_Referencia = reader["Numero_Referencia"]?.ToString(),
                    Observacion = reader["Observacion"]?.ToString()
                });
            }

            return lista;
        }

        #region // Métodos para Facturación Electrónica (LogFacturaElectronica)

        /// <summary>
        /// Inserta un nuevo registro en LogFacturaElectronica usando Stored Procedure
        /// </summary>
        public async Task<bool> InsertLogFacturaElectronica(LogFacturaElectronica log)
        {
            try
            {
                using var connection = new SqlConnection(_connectionStrings);
                using var command = new SqlCommand("Proc_LogFacturaElectronica_Insert", connection)
                {
                    CommandType = CommandType.StoredProcedure
                };

                command.Parameters.AddWithValue("@Numero_Factura", log.Numero_Factura);
                command.Parameters.AddWithValue("@Literal", log.Literal ?? "A");
                command.Parameters.AddWithValue("@DocumentoId_EasyConexion", log.DocumentoId_EasyConexion ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@VoucherNumber_DGII", log.VoucherNumber_DGII ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@Estado", log.Estado ?? "PEND");
                command.Parameters.AddWithValue("@Respuesta_JSON", log.Respuesta_JSON ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@Fecha_Envio", log.Fecha_Envio);
                command.Parameters.AddWithValue("@Error_Descripcion", log.Error_Descripcion ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@Usuario", log.Usuario ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@QR_Url", log.QR_Url ?? (object)DBNull.Value);

                await connection.OpenAsync();
                int rowsAffected = await command.ExecuteNonQueryAsync();

                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError($"❌ Error en InsertLogFacturaElectronica: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Actualiza un registro en LogFacturaElectronica usando Stored Procedure
        /// </summary>
        public async Task<bool> UpdateLogFacturaElectronica(LogFacturaElectronica log)
        {
            try
            {
                using var connection = new SqlConnection(_connectionStrings);
                using var command = new SqlCommand("Proc_LogFacturaElectronica_Update", connection)
                {
                    CommandType = CommandType.StoredProcedure
                };

                command.Parameters.AddWithValue("@Numero_Factura", log.Numero_Factura);
                command.Parameters.AddWithValue("@Literal", log.Literal ?? "A");
                command.Parameters.AddWithValue("@DocumentoId_EasyConexion", log.DocumentoId_EasyConexion ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@VoucherNumber_DGII", log.VoucherNumber_DGII ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@Estado", log.Estado ?? "PEND");
                command.Parameters.AddWithValue("@Respuesta_JSON", log.Respuesta_JSON ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@Fecha_Confirmacion", log.Fecha_Confirmacion ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@Error_Descripcion", log.Error_Descripcion ?? (object)DBNull.Value);
                command.Parameters.AddWithValue("@QR_Url", log.QR_Url ?? (object)DBNull.Value);

                await connection.OpenAsync();
                int rowsAffected = await command.ExecuteNonQueryAsync();

                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError($"❌ Error en UpdateLogFacturaElectronica: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Obtiene el log de una factura específica usando Stored Procedure
        /// </summary>
        public async Task<LogFacturaElectronica> GetLogFacturaElectronica(int numeroFactura, string literal)
        {
            try
            {
                using var connection = new SqlConnection(_connectionStrings);
                using var command = new SqlCommand("Proc_LogFacturaElectronica_GetByNumeroFacturaLiteral", connection)
                {
                    CommandType = CommandType.StoredProcedure
                };

                command.Parameters.AddWithValue("@Numero_Factura", numeroFactura);
                command.Parameters.AddWithValue("@Literal", literal ?? "A");

                await connection.OpenAsync();
                using var reader = await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    return new LogFacturaElectronica
                    {
                        IDLog = reader.GetInt32(reader.GetOrdinal("ID_Log")),
                        Numero_Factura = reader.GetInt32(reader.GetOrdinal("Numero_Factura")),
                        Literal = reader.GetString(reader.GetOrdinal("Literal")),
                        DocumentoId_EasyConexion = reader.IsDBNull(reader.GetOrdinal("DocumentoId_EasyConexion")) ? null : reader.GetInt32(reader.GetOrdinal("DocumentoId_EasyConexion")),
                        VoucherNumber_DGII = reader.IsDBNull(reader.GetOrdinal("VoucherNumber_DGII")) ? null : reader.GetString(reader.GetOrdinal("VoucherNumber_DGII")),
                        Estado = reader.GetString(reader.GetOrdinal("Estado")),
                        Respuesta_JSON = reader.IsDBNull(reader.GetOrdinal("Respuesta_JSON")) ? null : reader.GetString(reader.GetOrdinal("Respuesta_JSON")),
                        Fecha_Envio = reader.GetDateTime(reader.GetOrdinal("Fecha_Envio")),
                        Fecha_Confirmacion = reader.IsDBNull(reader.GetOrdinal("Fecha_Confirmacion")) ? null : reader.GetDateTime(reader.GetOrdinal("Fecha_Confirmacion")),
                        Error_Descripcion = reader.IsDBNull(reader.GetOrdinal("Error_Descripcion")) ? null : reader.GetString(reader.GetOrdinal("Error_Descripcion")),
                        Usuario = reader.IsDBNull(reader.GetOrdinal("Usuario")) ? null : reader.GetString(reader.GetOrdinal("Usuario")),
                        Fecha_Registro = reader.GetDateTime(reader.GetOrdinal("Fecha_Registro")),
                        QR_Url = reader.IsDBNull(reader.GetOrdinal("QR_Url")) ? null : reader.GetString(reader.GetOrdinal("QR_Url"))
                    };
                }

                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError($"❌ Error en GetLogFacturaElectronica: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Obtiene todas las facturas con estado PEND usando Stored Procedure
        /// </summary>
        public async Task<List<LogFacturaElectronica>> GetLogFacturasElectronicasPendientes()
        {
            try
            {
                var logs = new List<LogFacturaElectronica>();

                using var connection = new SqlConnection(_connectionStrings);
                using var command = new SqlCommand("Proc_LogFacturaElectronica_GetPendientes", connection)
                {
                    CommandType = CommandType.StoredProcedure
                };

                await connection.OpenAsync();
                using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    logs.Add(new LogFacturaElectronica
                    {
                        IDLog = reader.GetInt32(reader.GetOrdinal("ID_Log")),
                        Numero_Factura = reader.GetInt32(reader.GetOrdinal("Numero_Factura")),
                        Literal = reader.GetString(reader.GetOrdinal("Literal")),
                        DocumentoId_EasyConexion = reader.IsDBNull(reader.GetOrdinal("DocumentoId_EasyConexion")) ? null : reader.GetInt32(reader.GetOrdinal("DocumentoId_EasyConexion")),
                        VoucherNumber_DGII = reader.IsDBNull(reader.GetOrdinal("VoucherNumber_DGII")) ? null : reader.GetString(reader.GetOrdinal("VoucherNumber_DGII")),
                        Estado = reader.GetString(reader.GetOrdinal("Estado")),
                        Respuesta_JSON = reader.IsDBNull(reader.GetOrdinal("Respuesta_JSON")) ? null : reader.GetString(reader.GetOrdinal("Respuesta_JSON")),
                        Fecha_Envio = reader.GetDateTime(reader.GetOrdinal("Fecha_Envio")),
                        Fecha_Confirmacion = reader.IsDBNull(reader.GetOrdinal("Fecha_Confirmacion")) ? null : reader.GetDateTime(reader.GetOrdinal("Fecha_Confirmacion")),
                        Error_Descripcion = reader.IsDBNull(reader.GetOrdinal("Error_Descripcion")) ? null : reader.GetString(reader.GetOrdinal("Error_Descripcion")),
                        Usuario = reader.IsDBNull(reader.GetOrdinal("Usuario")) ? null : reader.GetString(reader.GetOrdinal("Usuario")),
                        Fecha_Registro = reader.GetDateTime(reader.GetOrdinal("Fecha_Registro")),
                        QR_Url = reader.IsDBNull(reader.GetOrdinal("QR_Url")) ? null : reader.GetString(reader.GetOrdinal("QR_Url"))
                    });
                }

                return logs;
            }
            catch (Exception ex)
            {
                _logger.LogError($"❌ Error en GetLogFacturasElectronicasPendientes: {ex.Message}");
                throw;
            }
        }

        #endregion

        #region M�todos As�ncronos para Tracking

        public async Task<T> ExecuteScalarAsync<T>(string query, params SqlParameter[] parameters)
        {
            using var connection = new SqlConnection(_connectionStrings);
            using var command = new SqlCommand(query, connection);
            if (parameters != null) command.Parameters.AddRange(parameters);
            await connection.OpenAsync();
            var result = await command.ExecuteScalarAsync();
            return result == null || result == DBNull.Value ? default(T) : (T)Convert.ChangeType(result, typeof(T));
        }

        public async Task<DataTable> ExecuteDataTableAsync(string query, params SqlParameter[] parameters)
        {
            using var connection = new SqlConnection(_connectionStrings);
            using var command = new SqlCommand(query, connection);
            if (parameters != null) command.Parameters.AddRange(parameters);
            await connection.OpenAsync();
            using var adapter = new SqlDataAdapter(command);
            var dataTable = new DataTable();
            await Task.Run(() => adapter.Fill(dataTable));
            return dataTable;
        }

        public async Task<int> ExecuteNonQueryAsync(string query, params SqlParameter[] parameters)
        {
            using var connection = new SqlConnection(_connectionStrings);
            using var command = new SqlCommand(query, connection);
            if (parameters != null) command.Parameters.AddRange(parameters);
            await connection.OpenAsync();
            return await command.ExecuteNonQueryAsync();
        }

        public async Task<(bool, string)> InsertFacturaProveedor2Dual(Facturas factura, List<DetalleFactura> detalles, string usuario, string rncEmisor, NotaCreditoInfo notaCreditoInfo = null)
        {
            if (factura == null || detalles == null || detalles.Count == 0)
                return (false, "Factura o detalles inválidos");

            factura.RNC = NormalizarRncReceptor(factura.RNC);

            if (string.IsNullOrWhiteSpace(factura.NcfNumero) || string.IsNullOrWhiteSpace(rncEmisor))
                return (false, "NCF o RNC del emisor inválido");

            try
            {
                if (string.IsNullOrWhiteSpace(_seguridadConnectionString) || string.IsNullOrWhiteSpace(_proveedor2ConnectionString))
                    return (false, "Error de conexión: cadenas de conexión no disponibles");

                var okLocal = await InsertFacturaProveedor2EnConexion(_seguridadConnectionString, factura, detalles, usuario, rncEmisor, notaCreditoInfo);
                if (!okLocal)
                    return (false, "Error al insertar factura en base de datos local");

                var okRemoto = await InsertFacturaProveedor2EnConexion(_proveedor2ConnectionString, factura, detalles, usuario, rncEmisor, notaCreditoInfo);
                if (!okRemoto)
                    return (false, "Error al insertar factura en Proveedor 2");

                await Task.Delay(1000);  // Reducido de 3000 a 1000ms, dando tiempo inicial mínimo

                var (estatusFinal, errorMsg, codigoSeguridad, fechaFirma) = await VerificaryActualizarEstatusProveedor2Async(factura.NcfNumero, rncEmisor);

                // NC: "N" + literal real de la factura (NA, NB...) que llega en notaCreditoInfo; sin él, "NC" como antes. Factura normal: "A" como antes.
                var literalLog = notaCreditoInfo != null
                    ? (string.IsNullOrWhiteSpace(notaCreditoInfo.LiteralLog) ? "NC" : notaCreditoInfo.LiteralLog)
                    : "A";

                if (estatusFinal)
                {
                    string qrUrl = null;
                    var estadoLog = "PEND";
                    // (true + detalle) = pendiente por un error propio del proveedor: queda en el log y NO anula la factura
                    string errorLog = string.IsNullOrWhiteSpace(errorMsg) ? "Pendiente confirmación final de Proveedor 2" : errorMsg;
                    // ACEPTADA solo con código de seguridad Y sin error del proveedor
                    if (!string.IsNullOrWhiteSpace(codigoSeguridad) && string.IsNullOrWhiteSpace(errorMsg))
                    {
                        qrUrl = ConstruirQrUrl(factura, rncEmisor, factura.NcfNumero, factura.Total, codigoSeguridad, fechaFirma);
                        estadoLog = "ACEPTADA";
                        errorLog = null;
                    }

                    await GuardarLogFacturaElectronica(factura.NumeroFactura, literalLog, estadoLog, errorLog, qrUrl, usuario, factura.NcfNumero);
                }
                else
                {
                    await GuardarLogFacturaElectronica(factura.NumeroFactura, literalLog, "RECHAZADO_DGII", errorMsg, null, usuario, factura.NcfNumero);
                }

                return (estatusFinal, errorMsg);
            }
            catch (Exception ex)
            {
                return (false, $"Error procesando factura: {ex.Message}");
            }
        }

        private async Task<bool> InsertFacturaProveedor2EnConexion(string connectionString, Facturas factura, List<DetalleFactura> detalles, string usuario, string rncEmisor, NotaCreditoInfo notaCreditoInfo)
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();

            await using var tx = connection.BeginTransaction();

            try
            {
                foreach (var det in detalles)
                {
                    var esRegimenEspecial = factura.NcfTipoNumero == 44;
                    await using var cmdDet = new SqlCommand(@"
INSERT INTO dbo.PIVOT_FACTURAS_DET
(COMPANIA,SUCURSAL,TIPO_DOCUMENTO_COMPANIA,COD_EMPRESA,COD_SUCURSAL,TIPO_DOCUMENTO,NUM_DOCUMENTO,RNC_EMISOR,ENCF,COD_PRODUCTO,TIPO_PRODUCTO,UND_MEDIDA,DESCRIPCION,CANTIDAD,PRECIO,IND_IMP,IND_EXENTO,TASA_IMPUESTO,PORC_DESCUENTO,MONTO_DESCUENTO,SUB_TOTAL,IMPUESTO,TOTAL)
VALUES
(@COMPANIA,@SUCURSAL,@TIPO_DOCUMENTO_COMPANIA,@COD_EMPRESA,@COD_SUCURSAL,@TIPO_DOCUMENTO,@NUM_DOCUMENTO,@RNC_EMISOR,@ENCF,@COD_PRODUCTO,@TIPO_PRODUCTO,@UND_MEDIDA,@DESCRIPCION,@CANTIDAD,@PRECIO,@IND_IMP,@IND_EXENTO,@TASA_IMPUESTO,@PORC_DESCUENTO,@MONTO_DESCUENTO,@SUB_TOTAL,@IMPUESTO,@TOTAL)", connection, tx);

                    cmdDet.Parameters.AddWithValue("@COMPANIA", "1");
                    cmdDet.Parameters.AddWithValue("@SUCURSAL", factura.IdSucursal ?? "1");
                    cmdDet.Parameters.AddWithValue("@TIPO_DOCUMENTO_COMPANIA", 1);
                    cmdDet.Parameters.AddWithValue("@COD_EMPRESA", int.TryParse(factura.IdEmpresa, out var idEmp) ? idEmp : 1);
                    cmdDet.Parameters.AddWithValue("@COD_SUCURSAL", int.TryParse(factura.IdSucursal, out var idSuc) ? idSuc : (object)DBNull.Value);
                    cmdDet.Parameters.AddWithValue("@TIPO_DOCUMENTO", notaCreditoInfo != null ? "NC" : "FT");
                    cmdDet.Parameters.AddWithValue("@NUM_DOCUMENTO", factura.NumeroFactura.ToString());
                    cmdDet.Parameters.AddWithValue("@RNC_EMISOR", rncEmisor);
                    cmdDet.Parameters.AddWithValue("@ENCF", factura.NcfNumero);
                    cmdDet.Parameters.AddWithValue("@COD_PRODUCTO", det.IdEquipo ?? string.Empty);
                    cmdDet.Parameters.AddWithValue("@TIPO_PRODUCTO", 1);
                    cmdDet.Parameters.AddWithValue("@UND_MEDIDA", "43");
                    cmdDet.Parameters.AddWithValue("@DESCRIPCION", det.Descripcion ?? det.IdEquipo ?? "ITEM");
                    cmdDet.Parameters.AddWithValue("@CANTIDAD", det.Cantidad);
                    cmdDet.Parameters.AddWithValue("@PRECIO", det.SubTotal);
                    cmdDet.Parameters.AddWithValue("@IND_IMP", esRegimenEspecial ? "N" : det.Itbis > 0 ? "S" : "N");
                    cmdDet.Parameters.AddWithValue("@IND_EXENTO", esRegimenEspecial ? "S" : det.Itbis > 0 ? "N" : "S");
                    cmdDet.Parameters.AddWithValue("@TASA_IMPUESTO", esRegimenEspecial ? 0 : det.Itbis > 0 ? 18 : 0);
                    cmdDet.Parameters.AddWithValue("@PORC_DESCUENTO", 0);
                    // El descuento ya está aplicado en SubTotal/PRECIO (neto): regla compartida con el proveedor 1 (DescuentoComprobante).
                    cmdDet.Parameters.AddWithValue("@MONTO_DESCUENTO", DescuentoComprobante.DescuentoEnviado);
                    cmdDet.Parameters.AddWithValue("@SUB_TOTAL", det.SubTotal);
                    cmdDet.Parameters.AddWithValue("@IMPUESTO", esRegimenEspecial ? 0 : det.Itbis);
                    cmdDet.Parameters.AddWithValue("@TOTAL", det.Total);

                    await cmdDet.ExecuteNonQueryAsync();
                }

                var nombreCliente = "CONSUMIDOR FINAL";
                if (factura.NcfTipoNumero == 31)
                {
                    try
                    {
                        var clientes = Cliente_Consulta_Por_Id_Cliente(factura.IdCliente);
                        if (clientes != null && clientes.Rows.Count > 0)
                        {
                            var nombres = clientes.Rows[0]["Nombres"]?.ToString();
                            var apellidos = clientes.Rows[0]["Apellidos"]?.ToString();
                            nombreCliente = !string.IsNullOrWhiteSpace(nombres) ? nombres : "Cliente";
                            if (!string.IsNullOrWhiteSpace(apellidos))
                                nombreCliente += " " + apellidos;
                        }
                        else
                        {
                            nombreCliente = "Cliente";
                        }
                    }
                    catch (Exception)
                    {
                        nombreCliente = "Cliente";
                    }
                }

                DateTime? fechaVenceEncf = null;
                if (factura.NcfTipoNumero == 31 || factura.NcfTipoNumero == 44 || factura.NcfTipoNumero == 45)
                    fechaVenceEncf = await GetFechaVenceEncfTipoNfc(factura.NcfTipoNumero);


                var esConexionRemotaProveedor2 = connectionString.Contains("hstgr.cloud", StringComparison.OrdinalIgnoreCase);
                var sqlInsertEnc = esConexionRemotaProveedor2
                    ? @"
INSERT INTO dbo.PIVOT_FACTURAS_ENC
(COMPANIA,SUCURSAL,TIPO_DOCUMENTO_COMPANIA,COD_EMPRESA,COD_SUCURSAL,TIPO_DOCUMENTO,NUM_DOCUMENTO,RNC_EMISOR,NUM_RNC,NUM_CLIENTE,NOMBRE_CLIENTE,TIPO_INGRESO,FORMA_PAGO,MONEDA,FECHA_FACTURA,FECHA_VENCE_ENCF,TIPO_NCF,ENCF,ENCF_REFERENCIA,DOC_REFERENCIA,FECHA_DOC_REFERENCIA,COD_MODIFICACION,SUB_TOTAL,DESCUENTO,IMPUESTO,TOTAL,USUARIO_CREA,FECHA_REGISTRO,Indicador_NotaCredito,DIRECCION)
VALUES
(@COMPANIA,@SUCURSAL,@TIPO_DOCUMENTO_COMPANIA,@COD_EMPRESA,@COD_SUCURSAL,@TIPO_DOCUMENTO,@NUM_DOCUMENTO,@RNC_EMISOR,@NUM_RNC,@NUM_CLIENTE,@NOMBRE_CLIENTE,@TIPO_INGRESO,@FORMA_PAGO,@MONEDA,@FECHA_FACTURA,@FECHA_VENCE_ENCF,@TIPO_NCF,@ENCF,@ENCF_REFERENCIA,@DOC_REFERENCIA,@FECHA_DOC_REFERENCIA,@COD_MODIFICACION,@SUB_TOTAL,@DESCUENTO,@IMPUESTO,@TOTAL,@USUARIO_CREA,DATEADD(hour,-4,GETDATE()),@Indicador_NotaCredito,@DIRECCION)"
                    : @"
INSERT INTO dbo.PIVOT_FACTURAS_ENC
(COMPANIA,SUCURSAL,TIPO_DOCUMENTO_COMPANIA,COD_EMPRESA,COD_SUCURSAL,TIPO_DOCUMENTO,NUM_DOCUMENTO,RNC_EMISOR,NUM_RNC,NUM_CLIENTE,NOMBRE_CLIENTE,TIPO_INGRESO,FORMA_PAGO,MONEDA,FECHA_FACTURA,FECHA_VENCE_ENCF,TIPO_NCF,ENCF,ENCF_REFERENCIA,DOC_REFERENCIA,FECHA_DOC_REFERENCIA,COD_MODIFICACION,SUB_TOTAL,DESCUENTO,IMPUESTO,TOTAL,USUARIO_CREA,FECHA_REGISTRO,Indicador_NotaCredito,DIRECCION,ESTATUS)
VALUES
(@COMPANIA,@SUCURSAL,@TIPO_DOCUMENTO_COMPANIA,@COD_EMPRESA,@COD_SUCURSAL,@TIPO_DOCUMENTO,@NUM_DOCUMENTO,@RNC_EMISOR,@NUM_RNC,@NUM_CLIENTE,@NOMBRE_CLIENTE,@TIPO_INGRESO,@FORMA_PAGO,@MONEDA,@FECHA_FACTURA,@FECHA_VENCE_ENCF,@TIPO_NCF,@ENCF,@ENCF_REFERENCIA,@DOC_REFERENCIA,@FECHA_DOC_REFERENCIA,@COD_MODIFICACION,@SUB_TOTAL,@DESCUENTO,@IMPUESTO,@TOTAL,@USUARIO_CREA,DATEADD(hour,-4,GETDATE()),@Indicador_NotaCredito,@DIRECCION,@ESTATUS)";

                await using var cmdEnc = new SqlCommand(sqlInsertEnc, connection, tx);

                cmdEnc.Parameters.AddWithValue("@COMPANIA", "1");
                cmdEnc.Parameters.AddWithValue("@SUCURSAL", factura.IdSucursal ?? "1");
                cmdEnc.Parameters.AddWithValue("@TIPO_DOCUMENTO_COMPANIA", 1);
                cmdEnc.Parameters.AddWithValue("@COD_EMPRESA", int.TryParse(factura.IdEmpresa, out var codEmp) ? codEmp : 1);
                cmdEnc.Parameters.AddWithValue("@COD_SUCURSAL", int.TryParse(factura.IdSucursal, out var codSuc) ? codSuc : (object)DBNull.Value);
                cmdEnc.Parameters.AddWithValue("@TIPO_DOCUMENTO", notaCreditoInfo != null ? "NC" : "FT");
                cmdEnc.Parameters.AddWithValue("@NUM_DOCUMENTO", factura.NumeroFactura.ToString());
                cmdEnc.Parameters.AddWithValue("@RNC_EMISOR", rncEmisor);
                cmdEnc.Parameters.AddWithValue("@NUM_RNC", string.IsNullOrWhiteSpace(factura.RNC) ? (object)DBNull.Value : factura.RNC);
                cmdEnc.Parameters.AddWithValue("@NUM_CLIENTE", factura.IdCliente.ToString());
                cmdEnc.Parameters.AddWithValue("@NOMBRE_CLIENTE", nombreCliente);
                cmdEnc.Parameters.AddWithValue("@TIPO_INGRESO", "01");
                cmdEnc.Parameters.AddWithValue("@FORMA_PAGO", 1);
                cmdEnc.Parameters.AddWithValue("@MONEDA", "DOP");
                cmdEnc.Parameters.AddWithValue("@FECHA_FACTURA", factura.FechaRegistro);
                cmdEnc.Parameters.AddWithValue("@FECHA_VENCE_ENCF", (object)(fechaVenceEncf?.Date) ?? DBNull.Value);
                cmdEnc.Parameters.AddWithValue("@TIPO_NCF", factura.NcfTipoNumero);
                cmdEnc.Parameters.AddWithValue("@ENCF", factura.NcfNumero);
                cmdEnc.Parameters.AddWithValue("@ENCF_REFERENCIA", (object)notaCreditoInfo?.EncfReferencia ?? DBNull.Value);
                cmdEnc.Parameters.AddWithValue("@DOC_REFERENCIA", (object)notaCreditoInfo?.DocReferencia ?? DBNull.Value);
                cmdEnc.Parameters.AddWithValue("@FECHA_DOC_REFERENCIA", notaCreditoInfo != null ? (object)notaCreditoInfo.FechaDocReferencia : DBNull.Value);
                cmdEnc.Parameters.AddWithValue("@COD_MODIFICACION", notaCreditoInfo != null ? (object)notaCreditoInfo.CodModificacion : DBNull.Value);
                cmdEnc.Parameters.AddWithValue("@SUB_TOTAL", factura.SubTotal);
                // SUB_TOTAL ya viene neto (después del descuento) y el proveedor calcula MontoGravado = SUB_TOTAL - DESCUENTO: el descuento
                // no se vuelve a enviar (DescuentoComprobante).
                cmdEnc.Parameters.AddWithValue("@DESCUENTO", DescuentoComprobante.DescuentoEnviado);
                cmdEnc.Parameters.AddWithValue("@IMPUESTO", factura.NcfTipoNumero == 44 ? 0 : factura.Itbis);
                cmdEnc.Parameters.AddWithValue("@TOTAL", factura.Total);
                cmdEnc.Parameters.AddWithValue("@USUARIO_CREA", string.IsNullOrWhiteSpace(usuario) ? "Sistema" : usuario);
                cmdEnc.Parameters.AddWithValue("@Indicador_NotaCredito", factura.NcfTipoNumero == 34 ? 1 : 0);
                cmdEnc.Parameters.AddWithValue("@DIRECCION", "N/A");
                if (!esConexionRemotaProveedor2)
                    cmdEnc.Parameters.AddWithValue("@ESTATUS", "ENVIADA");

                await cmdEnc.ExecuteNonQueryAsync();

                await tx.CommitAsync();
                return true;
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return false;
            }
        }

        private async Task<DateTime?> GetFechaVenceEncfTipoNfc(int ncfTipoNumero)
        {            try
            {
                await using var cnTipoNfc = new SqlConnection(_connectionStrings);
                await cnTipoNfc.OpenAsync();

                await using var cmd = new SqlCommand(@"
SELECT TOP (1) CAST(Fecha_Vence_ENCF AS DATE)
FROM TIPO_NFC
WHERE NFCTipoNumero = @ncfTipoNumero", cnTipoNfc);

                cmd.Parameters.AddWithValue("@ncfTipoNumero", ncfTipoNumero);
                var result = await cmd.ExecuteScalarAsync();

                if (result == null || result == DBNull.Value)
                    return null;

                return Convert.ToDateTime(result).Date;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private async Task<(bool, string, string, DateTime?)> VerificaryActualizarEstatusProveedor2Async(string encf, string rncEmisor)
        {
            try
            {
                const int maxIntentos = 30;
                const int delayEntreIntentosMs = 2000;

                string ultimoEstatus = null;
                string ultimoStatusError = null;
                string ultimoCodigoSeguridad = null;
                string errorPrevio = null;
                DateTime? ultimaFechaFirma = null;
                bool encontradoFinal = false;

                for (int intento = 1; intento <= maxIntentos; intento++)
                {
                    await using var connection = new SqlConnection(_proveedor2ConnectionString);
                    await connection.OpenAsync();

                    await using var cmd = new SqlCommand(@"
SELECT TOP (1) ESTATUS, ESTATUS_ERROR, ENCF_CODIGO_SEGURIDAD, COALESCE(ENCF_FECHA_FIRMA, FECHA_REGISTRO) AS FECHA_FIRMA
FROM PIVOT_FACTURAS_ENC
WHERE ENCF = @encf AND RNC_EMISOR = @rncEmisor", connection);

                    cmd.Parameters.AddWithValue("@encf", encf);
                    cmd.Parameters.AddWithValue("@rncEmisor", rncEmisor);

                    await using var reader = await cmd.ExecuteReaderAsync();
                    if (!await reader.ReadAsync())
                    {
                        ultimoEstatus = "ENVIADO";
                        ultimoStatusError = "No encontrado aún en tabla remota";

                        if (intento < maxIntentos)
                        {
                            await Task.Delay(delayEntreIntentosMs);
                            continue;
                        }

                        // Se agotó la espera inicial sin respuesta final: mantener pendiente para reconciliación posterior
                        var timeoutNoEncontrado = $"Sin confirmación final luego de {maxIntentos} intentos. Pendiente respuesta de DGII en servidor remoto.";
                        await ActualizarEstatusLocal(encf, "ENVIADO", timeoutNoEncontrado, ultimaFechaFirma, rncEmisor);
                        return (true, null, null, ultimaFechaFirma);
                    }

                    var estatusRaw = reader["ESTATUS"]?.ToString();
                    var estatus = NormalizarEstatus(estatusRaw);
                    var statusError = reader["ESTATUS_ERROR"]?.ToString() ?? "";
                    var codigoSeguridad = reader["ENCF_CODIGO_SEGURIDAD"]?.ToString() ?? "";

                    DateTime? fechaFirma = null;
                    var fechaFirmaRaw = reader["FECHA_FIRMA"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(fechaFirmaRaw) && DateTime.TryParse(fechaFirmaRaw, out var fechaParsed))
                    {
                        fechaFirma = fechaParsed;
                    }

                    ultimoEstatus = estatus;
                    ultimoStatusError = statusError;
                    ultimoCodigoSeguridad = codigoSeguridad;
                    ultimaFechaFirma = fechaFirma;

                    // "Aceptado condicional" (la DGII aceptó con observaciones): se trata como aprobado y se avisa para revisarlo con el proveedor
                    if (estatus.Contains("CONDICIONAL"))
                    {
                        await ActualizarEstatusLocal(encf, estatus, statusError, fechaFirma, rncEmisor);
                        await AlertarComprobanteAsync("[ACEPTADO-CONDICIONAL] Comprobante aceptado condicionalmente (Proveedor 2)",
                            $"El e-NCF {encf} (RNC emisor {rncEmisor}) fue aceptado condicionalmente por la DGII. Detalle: {statusError}. Se trató como aprobado; revíselo con el proveedor.");
                        encontradoFinal = true;
                        return (true, null, codigoSeguridad, fechaFirma);
                    }

                    // ESTADO FINAL: ACEPTADO
                    if (estatus == "ACEPTADO")
                    {
                        bool okUpdate = await ActualizarEstatusLocal(encf, "ACEPTADO", null, fechaFirma, rncEmisor);
                        if (!okUpdate && intento < maxIntentos)
                        {
                            // Falló actualización local, reintentar sin perder estado final remoto
                            await Task.Delay(delayEntreIntentosMs);
                            continue;
                        }
                        encontradoFinal = true;
                        return (true, null, codigoSeguridad, fechaFirma);
                    }

                    // ESTADO FINAL: RECHAZADO
                    if (estatus == "RECHAZADO_DGII" || estatus == "RECHAZADO")
                    {
                        var msg = $"Factura rechazada por DGII (ESTATUS={estatus}). Detalle: {statusError}";
                        bool okUpdate = await ActualizarEstatusLocal(encf, estatus, statusError, fechaFirma, rncEmisor);
                        if (!okUpdate && intento < maxIntentos)
                        {
                            // Falló actualización local, reintentar sin perder estado final remoto
                            await Task.Delay(delayEntreIntentosMs);
                            continue;
                        }
                        encontradoFinal = true;
                        return (false, msg, null, fechaFirma);
                    }

                    // Error propio del proveedor mientras el comprobante no es final (p. ej. falla del firmador): si es el mismo error en dos
                    // consultas seguidas ya no es transitorio. Se deja de esperar y se devuelve como PENDIENTE (true + detalle), NUNCA como
                    // error: un error anularía la factura mientras el proveedor todavía puede procesarla. Solo el rechazo de la DGII es error.
                    if (!string.IsNullOrWhiteSpace(statusError))
                    {
                        if (string.Equals(statusError, errorPrevio, StringComparison.Ordinal))
                        {
                            await ActualizarEstatusLocal(encf, estatus, statusError, fechaFirma, rncEmisor);
                            await AlertarComprobanteAsync("[PROVEEDOR2-ERROR] Error del proveedor 2 con un comprobante",
                                $"El e-NCF {encf} (RNC emisor {rncEmisor}) está en estado '{estatus}' con el error del proveedor: {statusError}. Queda pendiente; revíselo con el proveedor.");
                            return (true, statusError, null, fechaFirma);   // sin código de seguridad: aunque el proveedor lo haya generado, el comprobante NO está aceptado
                        }
                        errorPrevio = statusError;
                    }
                    else
                    {
                        errorPrevio = null;
                    }

                    // Estado transitorio: seguir consultando hasta tener estado final o agotar tiempo de espera
                    await ActualizarEstatusLocal(encf, estatus, statusError, fechaFirma, rncEmisor);

                    if (intento < maxIntentos)
                    {
                        await Task.Delay(delayEntreIntentosMs);
                        continue;
                    }

                }

                // Se agotaron los reintentos sin estado final: no marcar error definitivo, mantener ENVIADO
                if (!encontradoFinal)
                {
                    var timeoutMsg = $"Sin confirmación final luego de {maxIntentos} intentos. Último estado remoto: {ultimoEstatus}.";
                    await ActualizarEstatusLocal(encf, "ENVIADO", string.IsNullOrWhiteSpace(ultimoStatusError) ? timeoutMsg : ultimoStatusError, ultimaFechaFirma, rncEmisor);
                    return (true, null, ultimoCodigoSeguridad, ultimaFechaFirma);
                }

                return (true, null, ultimoCodigoSeguridad, ultimaFechaFirma);
            }
            catch (Exception ex)
            {
                return (false, $"Error al verificar estatus: {ex.Message}", null, null);
            }
        }

        /// <summary>Actualiza la copia local de PIVOT_FACTURAS_ENC. Filtra por e-NCF Y RNC del emisor: el e-NCF se repite entre empresas.</summary>
        private async Task<bool> ActualizarEstatusLocal(string encf, string estatus, string statusError, DateTime? fechaFirma, string rncEmisor)
        {
            try
            {
                await using var connection = new SqlConnection(_seguridadConnectionString);
                await connection.OpenAsync();

                await using var cmd = new SqlCommand(@"
UPDATE PIVOT_FACTURAS_ENC
    SET ESTATUS = @estatus, ESTATUS_ERROR = @statusError, ENCF_FECHA_FIRMA = COALESCE(@fechaFirma, ENCF_FECHA_FIRMA)
WHERE ENCF = @encf AND RNC_EMISOR = @rncEmisor", connection);

                cmd.Parameters.AddWithValue("@rncEmisor", rncEmisor ?? "");
                cmd.Parameters.AddWithValue("@estatus", estatus ?? "");
                cmd.Parameters.AddWithValue("@statusError", (object)statusError ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@fechaFirma", (object)fechaFirma ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@encf", encf);

                int rowsAffected = await cmd.ExecuteNonQueryAsync();
                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                return false;
            }
        }

        private string ConstruirQrUrl(Facturas factura, string rncEmisor, string encf, decimal total, string codigoSeguridad, DateTime? fechaFirma)
        {
            try
            {
                // Tipo 31 y 34 (nota de crédito): URL completa del timbre
                var timbreCompleto = factura?.NcfTipoNumero == 31 || factura?.NcfTipoNumero == 34;

                if (timbreCompleto && string.IsNullOrWhiteSpace(_dgiQrBaseUrlFiscal))
                    return null;

                if (!timbreCompleto && string.IsNullOrWhiteSpace(_dgiQrBaseUrl))
                    return null;

                string url;
                if (timbreCompleto)
                    url = ArmarQrUrlCompleta(rncEmisor, factura.RNC, encf, factura.FechaRegistro, total, fechaFirma ?? DateTime.Now, codigoSeguridad);
                else
                    url = $"{_dgiQrBaseUrl}?rncemisor={rncEmisor}&encf={encf}&montototal={total:F2}&codigoseguridad={codigoSeguridad}";

                return url;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>URL completa del timbre (ConsultaTimbre). Null si no hay URL fiscal configurada.</summary>
        public string ArmarQrUrlCompleta(string rncEmisor, string rncComprador, string encf, DateTime fechaEmision, decimal total, DateTime fechaFirma, string codigoSeguridad)
        {
            if (string.IsNullOrWhiteSpace(_dgiQrBaseUrlFiscal))
                return null;

            var comprador = NormalizarRncReceptor(rncComprador);
            var fechaEmisionValor = fechaEmision.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
            var fechaFirmaValor = fechaFirma.ToString("dd-MM-yyyy HH:mm:ss", CultureInfo.InvariantCulture);

            // Igual que la URL que genera el proveedor 2: sin RncComprador cuando el comprador es consumidor final (sin RNC)
            // y con los dos puntos de la hora sin codificar (se lee igual; solo se codifican el espacio y los demás caracteres).
            var parametroComprador = comprador.Length > 0 ? $"&RncComprador={Uri.EscapeDataString(comprador)}" : "";
            var fechaFirmaEscapada = Uri.EscapeDataString(fechaFirmaValor).Replace("%3A", ":");

            return $"{_dgiQrBaseUrlFiscal}?RncEmisor={Uri.EscapeDataString(rncEmisor ?? "")}{parametroComprador}&ENCF={Uri.EscapeDataString(encf ?? "")}&FechaEmision={Uri.EscapeDataString(fechaEmisionValor)}&MontoTotal={total.ToString("F2", CultureInfo.InvariantCulture)}&FechaFirma={fechaFirmaEscapada}&CodigoSeguridad={Uri.EscapeDataString(codigoSeguridad ?? "")}";
        }

        /// <summary>
        /// QR completo de una NC aceptada en una consulta posterior: toma de la tabla remota (Proveedor 2) el código de seguridad,
        /// la fecha de firma y lo transmitido (RNC comprador, fecha, total). Null si falta algo o no hay URL fiscal.
        /// </summary>
        public async Task<string> ObtenerQrUrlNotaCreditoProveedor2(string encf, string rncEmisor)
        {
            await using var connection = new SqlConnection(_proveedor2ConnectionString);
            await connection.OpenAsync();

            await using var cmd = new SqlCommand(@"
SELECT TOP (1) ENCF_CODIGO_SEGURIDAD, COALESCE(ENCF_FECHA_FIRMA, FECHA_REGISTRO) AS FECHA_FIRMA, NUM_RNC, FECHA_FACTURA, TOTAL
FROM PIVOT_FACTURAS_ENC
WHERE ENCF = @encf AND RNC_EMISOR = @rncEmisor", connection);

            cmd.Parameters.AddWithValue("@encf", encf);
            cmd.Parameters.AddWithValue("@rncEmisor", rncEmisor);

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return null;

            var codigo = reader["ENCF_CODIGO_SEGURIDAD"]?.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(codigo) || reader.IsDBNull(reader.GetOrdinal("FECHA_FIRMA")) || reader.IsDBNull(reader.GetOrdinal("FECHA_FACTURA")))
                return null;

            return ArmarQrUrlCompleta(rncEmisor, reader["NUM_RNC"]?.ToString(), encf,
                Convert.ToDateTime(reader["FECHA_FACTURA"]), Convert.ToDecimal(reader["TOTAL"]),
                Convert.ToDateTime(reader["FECHA_FIRMA"]), codigo.Trim());
        }

        private string NormalizarRncReceptor(string rnc)
        {
            if (string.IsNullOrWhiteSpace(rnc))
                return string.Empty;

            return rnc
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty)
                .Replace("\t", string.Empty)
                .Trim();
        }

        private string NormalizarEstatus(string estatus)
        {
            if (string.IsNullOrWhiteSpace(estatus))
                return "";

            // Normalizar: trim, uppercase, remover espacios extras
            var normalized = estatus.Trim().ToUpper().Replace("  ", " ");

            // Mapeo de variaciones conocidas
            if (normalized == "ACEPTADA" || normalized == "ACEPTADO")
                return "ACEPTADO";
            if (normalized == "RECHAZADO_DGII" || normalized == "RECHAZADO DGII")
                return "RECHAZADO_DGII";
            if (normalized.StartsWith("RECHAZAD"))
                return "RECHAZADO";

            return normalized;
        }

        private async Task GuardarLogFacturaElectronica(int numeroFactura, string literal, string estado, string errorDescripcion, string qrUrl, string usuario, string voucherNumberDgii)
        {
            try
            {
                var log = new LogFacturaElectronica
                {
                    Numero_Factura = numeroFactura,
                    Literal = string.IsNullOrWhiteSpace(literal) ? "A" : literal,
                    VoucherNumber_DGII = string.IsNullOrWhiteSpace(voucherNumberDgii) ? null : voucherNumberDgii,
                    Estado = string.IsNullOrWhiteSpace(estado) ? "PEND" : estado,
                    Error_Descripcion = errorDescripcion,
                    Usuario = usuario,
                    QR_Url = qrUrl,
                    Fecha_Envio = DateTime.Now
                };

                // Las notas de crédito (literal que empieza con "N") se reintentan sobre el mismo registro: si la anterior fue
                // rechazada, se actualiza en vez de chocar con el índice único (número, literal). Las facturas normales no cambian.
                var existente = literal != null && literal.StartsWith("N", StringComparison.OrdinalIgnoreCase)
                    ? await GetLogFacturaElectronica(numeroFactura, log.Literal)
                    : null;
                if (existente != null)
                {
                    existente.VoucherNumber_DGII = log.VoucherNumber_DGII;
                    existente.Estado = log.Estado;
                    existente.Error_Descripcion = log.Error_Descripcion;
                    existente.QR_Url = log.QR_Url;
                    existente.Fecha_Confirmacion = log.Estado == "ACEPTADA" ? DateTime.Now : (DateTime?)null;
                    await UpdateLogFacturaElectronica(existente);
                }
                else
                {
                    await InsertLogFacturaElectronica(log);
                }
            }
            catch (Exception ex)
            {
                throw ex;
            }
        }

        #endregion

        /// <summary>
        /// Obtiene un tipo de pago por su ID, incluyendo el código DGI
        /// </summary>
        public Tipos_Pagos Tipo_Pagos_GetById(int idTipoPago)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = @"
                    SELECT
                        ID_Tipo_Pagos,
                        Descripcion_Tipo_Pagos,
                        ISNULL(Codigo_DGI, '01') AS Codigo_DGI
                    FROM Tipos_Pagos_Cata
                    WHERE ID_Tipo_Pagos = @IdTipoPago";

                cmd.Parameters.AddWithValue("@IdTipoPago", idTipoPago);

                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        return new Tipos_Pagos
                        {
                            ID_Tipo_Pagos = Convert.ToInt32(reader["ID_Tipo_Pagos"]),
                            Descripcion_Tipo_Pagos = reader["Descripcion_Tipo_Pagos"]?.ToString(),
                            Codigo_DGI = reader["Codigo_DGI"]?.ToString() ?? "01"  // Defecto: Efectivo
                        };
                    }
                }

                // Si no existe, retornar un tipo de pago por defecto
                _logger.LogWarning($"Tipo de pago con ID {idTipoPago} no encontrado. Retornando defecto (Efectivo).");
                return new Tipos_Pagos
                {
                    ID_Tipo_Pagos = idTipoPago,
                    Descripcion_Tipo_Pagos = "Desconocido",
                    Codigo_DGI = "01"  // Defecto: Efectivo
                };
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error al obtener tipo de pago por ID {idTipoPago}: {ex.Message}");
                throw;
            }
            finally
            {
                cn.Close();
            }
        }

        public ReciboAbonoDTO GetReciboAbono(int idCliente, int numeroFactura, int idSucursal)
        {
            cn.Open();
            try
            {
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Proc_ReciboAbono_Consulta";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@IdCliente", idCliente);
                cmd.Parameters.AddWithValue("@NumeroFactura", numeroFactura);
                cmd.Parameters.AddWithValue("@IdSucursal", idSucursal);

                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                if (dt.Rows.Count == 0)
                {
                    return null;
                }

                DataRow row = dt.Rows[0];

                return new ReciboAbonoDTO
                {
                    Id              = row["Id"] == DBNull.Value ? 0 : Convert.ToInt32(row["Id"]),
                    NombreCliente   = row["NombreCliente"].ToString(),
                    ApellidoCliente = row["ApellidoCliente"].ToString(),
                    NumeroFactura   = row["Numero_factura"] == DBNull.Value ? "" : row["Numero_factura"].ToString(),
                    TotalFactura    = row["Total_Factura"] == DBNull.Value ? 0 : Convert.ToDecimal(row["Total_Factura"]),
                    TotalAbono      = row["Total_Abono"] == DBNull.Value ? 0 : Convert.ToDecimal(row["Total_Abono"]),
                    Pendiente       = row["Pendiente"] == DBNull.Value ? 0 : Convert.ToDecimal(row["Pendiente"]),
                    TipoFactura     = row["Tipo_Factura"].ToString(),
                    TipoPago        = row["Tipo_Pago"].ToString(),
                    Nota            = row["Nota"].ToString(),
                    Usuario         = row["Usuario"].ToString(),
                    FechaRegistro   = row["Fecha_registro"] == DBNull.Value ? DateTime.Now : Convert.ToDateTime(row["Fecha_registro"])
                };
            }
            catch (Exception)
            {
                throw;
            }
        }

        #region -------------- Laptops --------------------------
        public DataTable Equipo_Configuracion_Guardar(EquipoConfiguracion configuracion)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Configuracion_Guardar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", configuracion.Imei);
                cmd.Parameters.AddWithValue("@Ram_GB", (object)configuracion.Ram_GB ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Ram_Tipo", (object)configuracion.Ram_Tipo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Almacenamiento_GB", (object)configuracion.Almacenamiento_GB ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Almacenamiento_Tipo", (object)configuracion.Almacenamiento_Tipo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Notas", (object)configuracion.Notas ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Usuario", configuracion.Usuario);
                // Módulos (memorias / discos) en JSON; sin lista, el SP arma 1 módulo por RAM y 1 por almacenamiento
                var pModulos = cmd.Parameters.Add("@Modulos", SqlDbType.NVarChar, -1);
                pModulos.Value = ModulosAJson(configuracion.Modulos) ?? (object)DBNull.Value;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                // La espejo debe guardar los módulos con los MISMOS ID_Modulo (los usan el cambio de pieza y la corrección)
                pModulos.Value = ModulosAJson(Equipo_Configuracion_Modulos_Consultar(configuracion.Imei)) ?? (object)DBNull.Value;
                _sync.Ejecutar("Equipo_Configuracion_Guardar", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>JSON de módulos que espera Equipo_Configuracion_Guardar (nombres exactos, OPENJSON distingue mayúsculas).</summary>
        private static string ModulosAJson(IEnumerable<EquipoModuloConfiguracion> modulos)
        {
            if (modulos == null) return null;
            var lista = modulos.Select(m => new
            {
                idModulo = m.IdModulo,
                tipoPieza = m.TipoPieza,
                capacidadGB = m.CapacidadGB,
                idModeloComponente = m.IdModeloComponente
            }).ToList();
            return lista.Count == 0 ? null : Newtonsoft.Json.JsonConvert.SerializeObject(lista);
        }

        /// <summary>Módulos activos de la laptop con su ID (para replicarlos igual en la espejo).</summary>
        private static string ModulosAJson(DataTable modulos)
        {
            if (modulos == null || modulos.Rows.Count == 0) return null;
            return ModulosAJson(modulos.Rows.Cast<DataRow>().Select(r => new EquipoModuloConfiguracion
            {
                IdModulo = Convert.ToInt32(r["ID_Modulo"]),
                TipoPieza = Convert.ToString(r["Tipo_Pieza"]),
                CapacidadGB = Convert.ToInt32(r["Capacidad_GB"]),
                IdModeloComponente = Convert.ToInt32(r["ID_Modelo_Componente"])
            }));
        }

        /// <summary>Módulos (memorias / discos) instalados en la laptop.</summary>
        public DataTable Equipo_Configuracion_Modulos_Consultar(string imei)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Configuracion_Modulos_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", imei);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>Historial de correcciones manuales de los módulos de la laptop.</summary>
        public DataTable Equipo_Configuracion_Correcciones_Consultar(string imei)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Configuracion_Correcciones_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", imei);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>Modelos de componentes (RAM / discos) con su tipo, para elegir el modelo de cada módulo.</summary>
        public DataTable Componente_Modelos_Consultar()
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Componente_Modelos_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>Corrige modelo y/o capacidad de un módulo instalado (sin mover inventario ni costo) y lo replica a la espejo.</summary>
        public DataTable Equipo_Configuracion_Modulo_Corregir(EquipoModuloCorreccion correccion)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Configuracion_Modulo_Corregir";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Modulo", correccion.ID_Modulo);
                cmd.Parameters.AddWithValue("@ID_Modelo_Componente", correccion.ID_Modelo_Componente);
                cmd.Parameters.AddWithValue("@Capacidad_GB", correccion.Capacidad_GB);
                cmd.Parameters.AddWithValue("@Motivo", (object)correccion.Motivo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Usuario", correccion.Usuario);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                _sync.Ejecutar("Equipo_Configuracion_Modulo_Corregir", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        public DataTable Equipo_Configuracion_Consultar(string imei)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Configuracion_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", imei);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>
        /// Registra el cambio de pieza de una laptop. El SP es transaccional (todo o nada);
        /// solo si termina bien se replica a la BD espejo.
        /// </summary>
        public DataTable Equipo_Cambio_Pieza_Registrar(EquipoCambioPieza cambio)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_Registrar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", cambio.Imei);
                cmd.Parameters.AddWithValue("@Tipo_Pieza", cambio.Tipo_Pieza);
                cmd.Parameters.AddWithValue("@ID_Accesorio_Instalado", cambio.ID_Accesorio_Instalado);
                cmd.Parameters.AddWithValue("@Nueva_Capacidad_GB", (object)cambio.Nueva_Capacidad_GB ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Nuevo_Tipo", (object)cambio.Nuevo_Tipo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Modulo_Retirado", (object)cambio.ID_Modulo_Retirado ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Accesorio_Retirado", (object)cambio.ID_Accesorio_Retirado ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Destino_Retirada", (object)cambio.Destino_Retirada ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Tecnico", cambio.Tecnico);
                cmd.Parameters.AddWithValue("@ID_Almacen", cambio.ID_Almacen);
                cmd.Parameters.AddWithValue("@ID_PreFactura", (object)cambio.ID_PreFactura ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@ID_Reparacion", (object)cambio.ID_Reparacion ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Nuevo_Precio_Detalle", (object)cambio.Nuevo_Precio_Detalle ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Nuevo_Precio_Por_Mayor", (object)cambio.Nuevo_Precio_Por_Mayor ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Usuario", cambio.Usuario);
                cmd.Parameters.AddWithValue("@Horas_Max_Custodia", _laptopsHorasMaxCustodia);
                cmd.Parameters.AddWithValue("@Bloquear_Vencidos", _laptopsBloquearVencidos);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                // La espejo debe guardar el cambio con los MISMOS ID: el cambio (Recibir y EntregarCliente lo buscan por ID_Cambio),
                // el modulo nuevo, el accesorio de la pieza retirada y los accesorios que el SP haya creado.
                if (dt.Rows.Count > 0 && dt.Columns.Contains("ID_Cambio") && dt.Rows[0]["ID_Cambio"] != DBNull.Value)
                {
                    var fila = dt.Rows[0];
                    cmd.Parameters.AddWithValue("@ID_Cambio", Convert.ToInt32(fila["ID_Cambio"]));
                    if (dt.Columns.Contains("ID_Modulo_Instalado") && fila["ID_Modulo_Instalado"] != DBNull.Value)
                        cmd.Parameters.AddWithValue("@ID_Modulo_Instalado", Convert.ToInt32(fila["ID_Modulo_Instalado"]));
                    if (dt.Columns.Contains("ID_Accesorio_Retirado") && fila["ID_Accesorio_Retirado"] != DBNull.Value)
                    {
                        cmd.Parameters.Remove(cmd.Parameters["@ID_Accesorio_Retirado"]);
                        cmd.Parameters.AddWithValue("@ID_Accesorio_Retirado", Convert.ToInt64(fila["ID_Accesorio_Retirado"]));
                    }
                    if (dt.Columns.Contains("Accesorios_Creados") && fila["Accesorios_Creados"] != DBNull.Value)
                        cmd.Parameters.AddWithValue("@Accesorios_Ids", Convert.ToString(fila["Accesorios_Creados"]));
                }

                _sync.Ejecutar("Equipo_Cambio_Pieza_Registrar", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>
        /// Confirma la recepción de la pieza retirada que estaba en custodia (suma 1 al inventario).
        /// </summary>
        public DataTable Equipo_Cambio_Pieza_Recibir(EquipoCustodiaAccion accion)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_Recibir";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Cambio", accion.ID_Cambio);
                cmd.Parameters.AddWithValue("@Usuario", accion.Usuario);
                cmd.Parameters.AddWithValue("@Nota", (object)accion.Nota ?? DBNull.Value);
                // Costo y precios del accesorio (solo si no los tiene registrados); se actualizan en todos los almacenes
                cmd.Parameters.AddWithValue("@Costo_Equipo", (object)accion.Accesorio_Costo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Precio_Por_Mayor", (object)accion.Accesorio_Precio_Por_Mayor ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Precio_Detalle", (object)accion.Accesorio_Precio_Detalle ?? DBNull.Value);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();

                // Si la recepcion creo el accesorio en el almacen del cambio, la espejo debe crearlo con el mismo ID
                if (dt.Rows.Count > 0 && dt.Columns.Contains("Accesorio_Creado") && dt.Rows[0]["Accesorio_Creado"] != DBNull.Value)
                    cmd.Parameters.AddWithValue("@ID_Accesorio_Nuevo", Convert.ToInt64(dt.Rows[0]["Accesorio_Creado"]));

                _sync.Ejecutar("Equipo_Cambio_Pieza_Recibir", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>
        /// La pieza retirada en custodia se la lleva el cliente: se vuelve a sumar su costo a la laptop (R10).
        /// </summary>
        public DataTable Equipo_Cambio_Pieza_EntregarCliente(EquipoCustodiaAccion accion)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_EntregarCliente";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Cambio", accion.ID_Cambio);
                cmd.Parameters.AddWithValue("@Usuario", accion.Usuario);
                cmd.Parameters.AddWithValue("@Nota", (object)accion.Nota ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Nuevo_Precio_Detalle", (object)accion.Nuevo_Precio_Detalle ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Nuevo_Precio_Por_Mayor", (object)accion.Nuevo_Precio_Por_Mayor ?? DBNull.Value);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                _sync.Ejecutar("Equipo_Cambio_Pieza_EntregarCliente", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        public DataTable Equipo_Cambio_Pieza_Pendientes(string tecnico, int? idAlmacen, int horasMax)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_Pendientes";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Tecnico", string.IsNullOrWhiteSpace(tecnico) ? DBNull.Value : (object)tecnico);
                cmd.Parameters.AddWithValue("@ID_Almacen", (object)idAlmacen ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Horas_Max", horasMax);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        public DataTable Equipo_Cambio_Pieza_Equipo_Consultar(string imei)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_Equipo_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", imei);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        public DataTable Equipo_Cambio_Pieza_Accesorios(int idAlmacen, string tipoPieza, string filtro, bool soloConStock)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_Accesorios";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Almacen", idAlmacen);
                cmd.Parameters.AddWithValue("@Tipo_Pieza", string.IsNullOrWhiteSpace(tipoPieza) ? DBNull.Value : (object)tipoPieza);
                cmd.Parameters.AddWithValue("@Filtro", filtro ?? "");
                cmd.Parameters.AddWithValue("@SoloConStock", soloConStock);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>
        /// Anula un cambio de pieza (último de la laptop, con la pieza aún sin recibir): revierte stock, costo, módulos y
        /// configuración. Se replica a la espejo por ID_Cambio.
        /// </summary>
        public DataTable Equipo_Cambio_Pieza_Anular(EquipoCambioAnulacion anulacion)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_Anular";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@ID_Cambio", anulacion.ID_Cambio);
                cmd.Parameters.AddWithValue("@Usuario", anulacion.Usuario);
                cmd.Parameters.AddWithValue("@Motivo", (object)anulacion.Motivo ?? DBNull.Value);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                _sync.Ejecutar("Equipo_Cambio_Pieza_Anular", cmd.Parameters);
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>Movimientos de stock de accesorios (Accesorio_Movimiento + historia anterior), paginados.</summary>
        public DataTable Accesorio_Movimientos_Consultar(DateTime fechaInicio, DateTime fechaFinal, int sucursal, string filtro, string motivo, string usuario, int pageIndex, int pageSize)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Accesorio_Movimientos_Consultar";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Fecha_Inicio", fechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", fechaFinal);
                cmd.Parameters.AddWithValue("@Sucursal", sucursal);
                cmd.Parameters.AddWithValue("@Filtro", filtro ?? "");
                cmd.Parameters.AddWithValue("@Motivo", string.IsNullOrWhiteSpace(motivo) ? DBNull.Value : (object)motivo);
                cmd.Parameters.AddWithValue("@Usuario", string.IsNullOrWhiteSpace(usuario) ? DBNull.Value : (object)usuario);
                cmd.Parameters.AddWithValue("@PageIndex", pageIndex);
                cmd.Parameters.AddWithValue("@PageSize", pageSize);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>Totales de entradas y salidas por motivo, con los mismos filtros de la consulta de movimientos.</summary>
        public DataTable Accesorio_Movimientos_Resumen(DateTime fechaInicio, DateTime fechaFinal, int sucursal, string filtro, string motivo, string usuario)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Accesorio_Movimientos_Resumen";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Fecha_Inicio", fechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", fechaFinal);
                cmd.Parameters.AddWithValue("@Sucursal", sucursal);
                cmd.Parameters.AddWithValue("@Filtro", filtro ?? "");
                cmd.Parameters.AddWithValue("@Motivo", string.IsNullOrWhiteSpace(motivo) ? DBNull.Value : (object)motivo);
                cmd.Parameters.AddWithValue("@Usuario", string.IsNullOrWhiteSpace(usuario) ? DBNull.Value : (object)usuario);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        /// <summary>Existencia al inicio y al final del periodo, para cuadrar con las entradas y salidas.</summary>
        public DataTable Accesorio_Movimientos_Saldos(DateTime fechaInicio, DateTime fechaFinal, int sucursal, string filtro)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Accesorio_Movimientos_Saldos";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Fecha_Inicio", fechaInicio);
                cmd.Parameters.AddWithValue("@Fecha_Final", fechaFinal);
                cmd.Parameters.AddWithValue("@Sucursal", sucursal);
                cmd.Parameters.AddWithValue("@Filtro", filtro ?? "");
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }

        public DataTable Equipo_Cambio_Pieza_Historial(string imei)
        {
            try
            {
                cn.Open();
                SqlCommand cmd = cn.CreateCommand();
                cmd.CommandText = "Equipo_Cambio_Pieza_Historial";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Imei", imei);
                SqlDataAdapter da = new SqlDataAdapter(cmd);
                DataTable dt = new DataTable();
                da.Fill(dt);
                cn.Close();
                return dt;
            }
            catch (Exception)
            {
                if (cn.State == ConnectionState.Open) cn.Close();
                throw;
            }
        }
        #endregion
    }
}

