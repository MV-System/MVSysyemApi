using Microsoft.AspNetCore.Mvc;
using MVSystemApi.Model;
using MVSystemApi.Model_Negocio;
using MVSystemApi.Handlers;

namespace MVSystemApi.Controllers
{
    [Route("Utilidades")]
    [ApiController]
    [RequierePermiso(PermisosApi.VerUtilidades)]
    public class UtilidadesController : ControllerBase
    {
        private readonly Utilidades_Negocio AD;
        public UtilidadesController(Utilidades_Negocio _ad)
        {
            AD = _ad;
        }

        [HttpGet()]
        [Route("GetUtilidades")]
        public async Task<ActionResult<Utilidades>> Utilidades(int? sucursal, DateTime FI, DateTime FF)
        {

            try
            {
                var lista = await AD.GetUtilidadesAsync(sucursal, FI, FF);
                if (lista == null)
                {
                    return NotFound();
                }
                return Ok(lista);
            }

            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }
        [HttpGet()]
        [Route("GetUtilidadesAsync")]
        public async Task<ActionResult<Utilidades>> UtilidadesAsync(int? sucursal, DateTime FI, DateTime FF)
        {
            try
            {
                var lista = await AD.GetUtilidadesAsync(sucursal, FI, FF);
                if (lista == null)
                {
                    return NotFound();
                }
                return Ok(lista);
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }

        [HttpGet]
        [Route("GetDetalleAbonos")]
        public async Task<ActionResult<List<DTO.UtilidadAbonoDetalleDTO>>> GetDetalleAbonos(int? sucursal, DateTime FI, DateTime FF)
        {
            try
            {
                return Ok(await AD.GetDetalleAbonosAsync(sucursal, FI, FF));
            }
            catch (Exception ex)
            {
                return BadRequest(ErroresApi.Mensaje(ex));
            }
        }
    }
}
