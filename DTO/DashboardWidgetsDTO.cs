namespace DTO
{
    /// <summary>
    /// Widget "Top modelos mas vendidos" del Dashboard: totales por modelo (Proc_Dashboard_Top_Modelos).
    /// El ranking, el margen y la velocidad de venta los calcula el front con estos totales.
    /// </summary>
    public class DashboardTopModeloDTO
    {
        public string Modelo { get; set; }
        public int CantidadVendida { get; set; }
        public decimal TotalVentas { get; set; }
        public decimal TotalCostos { get; set; }
        public double DiasPromedioRotacion { get; set; }
    }

    /// <summary>
    /// Widget "Equipos con mas tiempo en inventario" del Dashboard: totales por modelo (Proc_Dashboard_Equipos_Lentos).
    /// La categoria y la sugerencia las calcula el front con DiasPromedio.
    /// </summary>
    public class DashboardEquipoLentoDTO
    {
        public string Modelo { get; set; }
        public int DiasPromedio { get; set; }
        public int CantidadEquipos { get; set; }
        public decimal CostoTotal { get; set; }
        public string Almacen { get; set; }
    }
}
