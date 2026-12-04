using System;
using System.Collections.Generic;
using System.Linq;

namespace MVSystemApi.Model
{
    /// <summary>
    /// Articulo libre de cotizacion: no existe en el inventario; el usuario escribe la descripcion, la cantidad y el precio.
    /// Tipo 6 en Tipos_Cata (SCRIPT_COTIZACION_LIBRE.sql). Solo se cotiza: nunca puede llegar a una factura ni a una prefactura.
    /// </summary>
    public static class ArticuloLibre
    {
        public const int IdTipo = 6;
        public const string IdEquipo = "LIBRE";
        /// <summary>Largo de Detalle_Cotizacion.Descripcion.</summary>
        public const int LargoDescripcion = 100;

        public const string MensajeEnFactura =
            "La cotización tiene artículos libres (no están en el inventario) y no se pueden facturar. " +
            "Quítelos o regístrelos en el inventario antes de facturar.";

        /// <summary>
        /// Valida las lineas libres de una cotizacion y las deja listas para guardar (descripcion sin espacios, codigo LIBRE).
        /// Devuelve el mensaje para el usuario, o null si todo esta bien. Las demas lineas no se tocan.
        /// </summary>
        public static string ValidarCotizacion(List<Articulo> articulos)
        {
            if (articulos == null) return null;

            foreach (var art in articulos.Where(a => a != null && a.IdTipo == IdTipo))
            {
                var descripcion = (art.Descripcion ?? "").Trim();
                if (descripcion.Length == 0)
                    return "Escriba la descripción del artículo libre.";
                if (descripcion.Length > LargoDescripcion)
                    return $"La descripción del artículo libre «{Recortar(descripcion)}» pasa de {LargoDescripcion} caracteres.";
                if (art.Cantidad <= 0)
                    return $"La cantidad del artículo libre «{Recortar(descripcion)}» debe ser mayor que 0.";
                if (art.Precio < 0)
                    return $"El precio del artículo libre «{Recortar(descripcion)}» no puede ser negativo.";

                art.Descripcion = descripcion;
                art.IdEquipo = IdEquipo;
            }

            return null;
        }

        /// <summary>True si alguna linea es un articulo libre.</summary>
        public static bool HayEn(IEnumerable<int> tipos) => tipos != null && tipos.Any(t => t == IdTipo);

        /// <summary>Lanza el error de negocio si alguna linea de una factura o prefactura es un articulo libre.</summary>
        public static void RechazarEnFactura(IEnumerable<int> tipos)
        {
            if (HayEn(tipos))
                throw new Exception(MensajeEnFactura);
        }

        private static string Recortar(string texto) => texto.Length <= 30 ? texto : texto.Substring(0, 30) + "…";
    }
}
