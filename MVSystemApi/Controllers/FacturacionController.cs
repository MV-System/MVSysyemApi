using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Claims;
using System.Data;
using System.Data.SqlClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MVSystemApi.Interfaz;
using MVSystemApi.Model;
using MVSystemApi.Model_Negocio;
using DTO;
using DTO.FacEDGI;
using MVSystemApi.Handlers;

// For more information on enabling MVC for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace MVSystemApi.Controllers
{
    [Route("Factura")]
    [ApiController]
    public class FacturacionController : ControllerBase
    {
        private readonly Facturas_Negocio AD;
        private readonly IAccesoDatos _accesoDatos;
        private readonly IFacEDGIService _facEDGIService;
        private readonly PagoMixto_Negocio _pagoMixtoNegocio;
        private readonly IServiceScopeFactory _serviceScopeFactory;
        private readonly ILogger<FacturacionController> _logger;

        public FacturacionController(Facturas_Negocio _en, IAccesoDatos accesoDatos, IFacEDGIService facEDGIService, IServiceScopeFactory serviceScopeFactory, ILogger<FacturacionController> logger)
        {
            _accesoDatos = accesoDatos;
            AD = _en;
            _facEDGIService = facEDGIService;
            _serviceScopeFactory = serviceScopeFactory;
            _pagoMixtoNegocio = new PagoMixto_Negocio();
            _logger = logger;
        }
        [HttpPost]
        [Route("PostFactura")]
        [RequierePermiso(PermisosApi.MantFacturacion, PermisosApi.CajaPreFacturas)]
        public async Task<ActionResult> PostFactura([FromBody] FacturaRegistroDTO request)
        {
            try
            {
                // Una factura sin cliente (ID en cero o inexistente) se guarda pero no aparece en la lista
                if (request == null || !_accesoDatos.ClienteExiste(request.IdCliente))
                    return BadRequest(new { error = "Debe seleccionar un cliente válido para facturar." });

                // Validar pago mixto si aplica
                if (request.IdTipoPago == 6)
                {
                    if (request.DetallesPagos == null || request.DetallesPagos.Count < 2)
                        return BadRequest(new { error = "Pago Mixto requiere al menos 2 métodos de pago" });

                    if (!_pagoMixtoNegocio.ValidarPagoMixto(request.Total, request.DetallesPagos))
                        return BadRequest(new { error = "La suma de pagos no coincide con el total de la factura" });

                    if (!_pagoMixtoNegocio.ValidarMontosPositivos(request.DetallesPagos))
                        return BadRequest(new { error = "Todos los montos de pago deben ser positivos" });

                    if (!_pagoMixtoNegocio.ValidarSinTiposDuplicados(request.DetallesPagos))
                        return BadRequest(new { error = "No se puede seleccionar el mismo tipo de pago más de una vez" });
                }

                // Abono inicial con tipo de pago: la factura se crea con abono 0 y el abono se registra
                // después con el mismo proceso de Cuentas por cobrar (así queda con su tipo de pago y retención)
                var abonoConTipoPago = request.IdTipoPago == 2 && request.Abono > 0 && request.IdTipoPagoAbono.HasValue;
                if (abonoConTipoPago && (request.IdTipoPagoAbono == 2 || request.IdTipoPagoAbono == 6))
                    return BadRequest(new { error = "El tipo de pago del abono no puede ser Crédito ni Mixto." });

                // Convertir DTO a modelo Facturas
                var factura = new Facturas
                {
                    NumeroFactura = request.NumeroFactura,
                    IdCliente = request.IdCliente,
                    IdVendedor = request.IdVendedor,
                    IdGarantia =Convert.ToInt32(request.Garantia),
                    IdTipoFactura = request.IdTipoFactura,
                    IdTipoPago = request.IdTipoPago,
                    NcfTipoNumero = request.NcfTipoNumero,
                    FechaRegistro = request.FechaRegistro,
                    fechaLimitePago = request.FechaLimitePago,
                    SubTotal = request.SubTotal,
                    Descuento = request.Descuento,
                    Itbis = request.Itbis,
                    Total = request.Total,
                    Abono = abonoConTipoPago ? 0 : (int)request.Abono,
                    RNC = request.RNC ?? "",
                    Nota = request.Nota ?? "",
                    Usuario = request.Usuario ?? "",
                    IdAlmacen = request.IdAlmacen,
                    empresa = request.Empresa ?? "",
                    IdEmpresa = request.IdEmpresa ?? "0",
                    IdSucursal = request.IdSucursal ?? "0",
                    CantidadArticulos = request.CantidadArticulos,
                    DetalleFacturaList = request.DetalleFacturaList?.Select(dto => new DetalleFactura
                    {
                        NumeroFactura = dto.NumeroFactura,
                        IdEquipo = dto.IdEquipo,
                        IdTipo = dto.IdTipo,
                        IdVendedor = request.IdVendedor,
                        IdTipoFactura = request.IdTipoFactura,
                        IdGarantia = dto.IdGarantia,
                        Cantidad = dto.Cantidad,
                        Precio = dto.Precio,
                        SubTotal = dto.SubTotal,
                        Descuento = dto.Descuento,
                        Itbis = dto.Itbis,
                        Total = dto.Total,
                        Usuario = dto.Usuario,
                        FechaRegistro = dto.FechaRegistro,
                        Descripcion = dto.Descripcion
                    }).ToList() ?? new List<DetalleFactura>()
                };

                // Preparar detalles de pago
                List<DetallePagoDTO> detallesPago;
                if (request.IdTipoPago == 6 && request.DetallesPagos?.Any() == true)
                {
                    detallesPago = request.DetallesPagos;
                }
                else
                {
                    detallesPago = new List<DetallePagoDTO>
                    {
                        new DetallePagoDTO
                        {
                            ID_Tipo_Pago = request.IdTipoPago,
                            Monto_Pago = request.Total,
                            Numero_Referencia = ""
                        }
                    };
                }

                // Guardar factura + artículos + pagos en una sola transacción
                var resultFactura = _accesoDatos.PostFacturaConPagos(factura, detallesPago);
                if (resultFactura == null)
                    return NotFound(new { error = "No se pudo guardar la factura" });

                // Asignar RNC de la empresa desde el token JWT
                var rncClaim = User?.FindFirst("Rnc")?.Value;
                if (!string.IsNullOrEmpty(rncClaim))
                    resultFactura.RncEmpresa = rncClaim;

                // Enviar factura a DGI de manera síncrona
                var errorDGI = await EnviarFacturaADGISincrono(resultFactura, factura.DetalleFacturaList, detallesPago);
                if (errorDGI != null)
                {
                    // DGI rechazó la factura: anularla
                    try
                    {
                        _accesoDatos.PostAnulaFactura(new FilterAnulaFactura
                        {
                            NumeroFactura = resultFactura.NumeroFactura,
                            IDsucursal = resultFactura.IdAlmacen?.ToString() ?? "0",
                            Usuario = request.Usuario ?? "Sistema",
                            Motivo = "Anulada automáticamente: la DGII rechazó la factura electrónica"
                        });
                    }
                    catch (Exception exAnula)
                    {
                        Console.WriteLine($"[DGI-ANULA-ERROR] No se pudo anular factura {resultFactura.NumeroFactura}: {exAnula.Message}");
                    }

                    // Si fue un rechazo de la DGII se muestra su motivo; el resto de errores técnicos no se expone
                    var detalleDgii = errorDGI.StartsWith("La DGII rechazó", StringComparison.OrdinalIgnoreCase) ? $" {errorDGI}" : " Intente nuevamente.";
                    return BadRequest(new { error = "La DGII no pudo procesar la factura." + detalleDgii, errorDGI = true });
                }

                // Registrar el abono inicial (después de la DGII, para no abonar una factura que se anula).
                // Si falla no se falla la factura: se avisa para que lo registren en Cuentas por cobrar.
                string advertencia = null;
                if (abonoConTipoPago)
                {
                    const string avisoAbono = "La factura se guardó, pero el abono no se pudo registrar; regístrelo en Cuentas por cobrar.";
                    try
                    {
                        var mensajeAbono = _accesoDatos.AbonoAfactura(new AbonoFacturaParam
                        {
                            Id_Cliente = resultFactura.IdCliente,
                            NumeroFactura = resultFactura.NumeroFactura,
                            MontoAbono = request.Abono,
                            IdTipoPago = request.IdTipoPagoAbono.Value,
                            Nota = "Abono inicial de la factura",
                            IdSucursal = resultFactura.IdAlmacen ?? request.IdAlmacen,
                            Usuario = request.Usuario ?? ""
                        }, out _);
                        if (mensajeAbono == null || !mensajeAbono.StartsWith("Abono aplicado correctamente", StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.LogWarning("Abono inicial de la factura {NumeroFactura} no registrado: {Mensaje}", resultFactura.NumeroFactura, mensajeAbono);
                            advertencia = avisoAbono;
                        }
                    }
                    catch (Exception exAbono)
                    {
                        _logger.LogError(exAbono, "Error al registrar el abono inicial de la factura {NumeroFactura}", resultFactura.NumeroFactura);
                        advertencia = avisoAbono;
                    }
                }

                return Ok(new { factura = resultFactura, mensaje = "Factura guardada exitosamente", advertencia });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ErroresApi.Mensaje(ex) });
            }
        }

        [HttpGet]
        [Route("GetDesglosePagos/{numeroFactura}")]
        [RequierePermiso(PermisosApi.ConsFacturas, PermisosApi.CajaPreFacturas)]
        public IActionResult GetDesglosePagos([FromRoute] int numeroFactura, [FromQuery] string tipoDocumento = "F")
        {
            try
            {
            var result = _accesoDatos.GetDetallesPagoFactura(numeroFactura, tipoDocumento);
                if (result == null)
                    return NotFound(new { error = "No se encontraron detalles de pago" });

                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ErroresApi.Mensaje(ex) });
            }
        }
        [HttpGet]
        [Route("GetFacturas")]
        [RequierePermiso(PermisosApi.ConsFacturas, PermisosApi.CajaPreFacturas)]
        public IActionResult GetFacturas([FromQuery] FacturaFilter consulta)
        {
            try
            {

                var result = AD.GetFacturas(consulta);
                if (result == null)return NotFound();
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }
        [HttpGet]
        [Route("GetDetalleFactura/{numeroFactura}/{sucursal}")]
        [RequierePermiso(PermisosApi.ConsFacturas, PermisosApi.CajaPreFacturas)]
        public IActionResult GetDetalleFactura([FromRoute] int numeroFactura, int sucursal)
        {
            try
            {
                var result = AD.GetDetalleFacturaConsulta(numeroFactura, sucursal);
                if (result == null)return NotFound();
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }
        [HttpGet]
        [Route("GetFacturaNumeroUltimo")]
        [RequierePermiso(PermisosApi.MantFacturacion)]
        public IActionResult GetFacturaNumeroUltimo()
        {
            try
            {
                var result = AD.GetFacturaNumeroUltimo();
                if (result == null) return NotFound();
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }
        [HttpPost]
        [RequierePermiso(PermisosApi.FacturaAnular)]
        [Route("PostAnulaFactura")]
        public ActionResult<FilterAnulaFactura> PostAnulaFactura(FilterAnulaFactura Anulafactura)
        {
            try
            {
                // La anulación manual exige el motivo (la anulación automática por rechazo de la DGII
                // llama directamente al acceso a datos con su propio motivo).
                if (Anulafactura == null || string.IsNullOrWhiteSpace(Anulafactura.Motivo) || Anulafactura.Motivo.Trim().Length < 5)
                {
                    return BadRequest("Debe indicar el motivo de la anulación (mínimo 5 caracteres).");
                }
                Anulafactura.Motivo = Anulafactura.Motivo.Trim();

                var result = _accesoDatos.PostAnulaFactura(Anulafactura);
                if (result == null)
                {
                    return NotFound();
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }
        [HttpPost]
        [RequierePermiso(PermisosApi.FacturaCambiaImei)]
        [Route("EditaDetalleFactura")]
        public ActionResult<EditaDetalleFactura> EditaDetalleFactura(EditaDetalleFactura EditaDetalleFactura)
        {
            try
            {
                var result = AD.EditaDetalleFactura(EditaDetalleFactura);
                if (result == null)
                {
                    return NotFound();
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }
        [HttpPost]
        [RequierePermiso(PermisosApi.FacturaRebaja)]
        [Route("DetalleFacturaRebajaEquipo")]
        public ActionResult<RebajaEquipoModel> DetalleFacturaRebajaEquipo(RebajaEquipoModel model)
        {
            try
            {
                var result = AD.RebajaEquipo(model);
                if (result == null)
                {
                    return NotFound();
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }

        /// <summary>
        /// Envía factura a DGI de manera síncrona. Retorna null si fue exitoso, o el mensaje de error si falló.
        /// </summary>
        private async Task<string> EnviarFacturaADGISincrono(Facturas facturaGuardada, List<DetalleFactura> detalles, List<DetallePagoDTO> detallesPagoDTO)
        {
            _logger.LogInformation($"[CTRL-DGI-1] INICIO EnviarFacturaADGISincrono Factura={facturaGuardada?.NumeroFactura}");
            _logger.LogInformation($"[CTRL-DGI-1] NcfTipo={facturaGuardada?.NcfTipoNumero}, NcfNumero={facturaGuardada?.NcfNumero}, Total={facturaGuardada?.Total}, IdAlmacen={facturaGuardada?.IdAlmacen}");

            // Verificar si la empresa está certificada para enviar a DGII
            var certificadoClaim = User?.FindFirst("Certificado")?.Value;
            _logger.LogInformation($"[CTRL-DGI-2] Certificado={certificadoClaim}");
            if (!string.Equals(certificadoClaim, "True", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation($"[CTRL-DGI-2] Empresa NO certificada, saltando envío DGI");
                return null;
            }

            // No enviar a DGII si el comprobante es "NO REQUERIDO" (NcfTipoNumero == 0)
            if (facturaGuardada.NcfTipoNumero == 0)
            {
                _logger.LogInformation($"[CTRL-DGI-2] NcfTipoNumero=0 (NO REQUERIDO), saltando envío DGI");
                return null;
            }

            try
            {
                var usuarioDelToken = User?.Identity?.Name ?? "Sistema";
                var rncDelToken = User?.FindFirst("Rnc")?.Value ?? "";
                var empresaDelToken = User?.FindFirst("Empresa")?.Value ?? "";
                var idProveedorClaim = User?.FindFirst("IdProveedor")?.Value ?? "1";
                int.TryParse(idProveedorClaim, out var idProveedor);
                if (idProveedor <= 0) idProveedor = 1;
                _logger.LogInformation($"[CTRL-DGI-3] Token: Usuario={usuarioDelToken}, RNC={rncDelToken}, Empresa={empresaDelToken}");
                _logger.LogInformation($"[CTRL-DGI-3] IdProveedor={idProveedorClaim}");

                // Convertir pagos DTO a modelo
                var pagos = detallesPagoDTO?.Select(p => new DetallesPagos_Factura
                {
                    Numero_Factura = facturaGuardada.NumeroFactura,
                    ID_Tipo_Pago = p.ID_Tipo_Pago,
                    Monto_Pago = p.Monto_Pago,
                    Numero_Referencia = p.Numero_Referencia
                }).ToList() ?? new List<DetallesPagos_Factura>();

                // Obtener el NCF de la BD
                _logger.LogInformation($"[CTRL-DGI-4] Obteniendo NCF de BD con SP_Reporte_Factura (Factura={facturaGuardada.NumeroFactura}, Sucursal={facturaGuardada.IdAlmacen})");
                using var cn = new SqlConnection(_accesoDatos.ConnectionString);
                using var cmd = new SqlCommand("SP_Reporte_Factura", cn);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Cod_Factura", facturaGuardada.NumeroFactura);
                cmd.Parameters.AddWithValue("@sucursal", facturaGuardada.IdAlmacen.Value);

                var da = new SqlDataAdapter(cmd);
                var dt = new DataTable();
                da.Fill(dt);

                _logger.LogInformation($"[CTRL-DGI-4] SP_Reporte_Factura devolvió {dt?.Rows?.Count ?? 0} filas");
                if (dt != null && dt.Rows.Count > 0 && dt.Columns.Contains("NCF"))
                {
                    facturaGuardada.NcfNumero = dt.Rows[0]["NCF"]?.ToString() ?? "";
                    _logger.LogInformation($"[CTRL-DGI-4] NCF obtenido: '{facturaGuardada.NcfNumero}'");
                }
                else
                {
                    _logger.LogWarning($"[CTRL-DGI-4] NCF NO encontrado en SP_Reporte_Factura");
                }

                if (idProveedor == 2)
                {
                    _logger.LogInformation("[CTRL-DGI-4] Proveedor 2 detectado, insertando en PIVOT local y remoto (detalle -> encabezado).");
                    var (okProveedor2, errorMsg) = await _accesoDatos.InsertFacturaProveedor2Dual(facturaGuardada, detalles, usuarioDelToken, rncDelToken);
                    return okProveedor2 ? null : errorMsg ?? "No se pudo registrar la factura en Proveedor 2";
                }

                _logger.LogInformation($"[CTRL-DGI-5] Detalles={detalles?.Count ?? 0}, Pagos={pagos?.Count ?? 0}");
                // Reintentar envío a DGI hasta 3 veces con espera entre intentos
                const int maxIntentos = 3;
                EasyConexionResponseDTO responseEDGI = null;
                for (int intento = 1; intento <= maxIntentos; intento++)
                {
                    _logger.LogInformation($"[CTRL-DGI-6] Intento {intento}/{maxIntentos} - Llamando EnviarFacturaADGII...");
                    responseEDGI = await _facEDGIService.EnviarFacturaADGII(facturaGuardada, detalles, pagos, usuarioDelToken, rncDelToken, empresaDelToken);
                    _logger.LogInformation($"[CTRL-DGI-6] Intento {intento} resultado: Success={responseEDGI?.Success}, Message={responseEDGI?.Message}");

                    if (responseEDGI?.Success == true)
                        return null; // Éxito

                    // La DGII rechazó el comprobante (documento ya creado en el proveedor): reenviar no lo arregla y gastaría otro e-NCF.
                    // Se devuelve como error para que la factura se anule.
                    if (responseEDGI?.RechazadaPorDgii == true)
                        return responseEDGI.Message;

                    _logger.LogWarning($"[CTRL-DGI-6] Intento {intento}/{maxIntentos} FALLÓ: {responseEDGI?.Message}");

                    if (intento < maxIntentos)
                        await Task.Delay(2000); // Esperar 2 segundos antes de reintentar
                }

                return responseEDGI?.Message ?? "Error desconocido al enviar a DGI";
            }
            catch (Exception ex)
            {
                _logger.LogError($"[CTRL-DGI-ERROR] Factura {facturaGuardada?.NumeroFactura}: {ex.Message}");
                _logger.LogError($"[CTRL-DGI-ERROR] InnerException: {ex.InnerException?.Message}");
                _logger.LogError($"[CTRL-DGI-ERROR] StackTrace: {ex.StackTrace}");
                return $"Error al comunicarse con DGI: {ErroresApi.Mensaje(ex)}";
            }
        }
    }
}
