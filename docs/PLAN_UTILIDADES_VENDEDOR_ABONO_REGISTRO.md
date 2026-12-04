# Plan – Vendedor en Utilidades, tipo de pago del abono inicial y lista agrupada en Registro de equipos

Revisado en `ventura` (front 5baa999, API 402e594). Rama: la que indique el usuario; `ventura` y producción no se tocan sin su autorización.
**Una tarea a la vez; entregar y esperar aprobación antes de seguir.** Agentes: `analista` revisa cada tarea antes de empezar, `explorador` ubica el código y `programador` hace el cambio.
Scripts SQL: idempotentes, primero en la base de pruebas; al desplegar, en principal y espejo. No ejecutar scripts en ninguna base.

---

## Tarea 1 – Utilidades: filtro por vendedor
Hoy Utilidades filtra solo por sucursal y fechas (`utilidades.component.ts` ~549; API `UtilidadesController` → `Ver_Utilidades_Precio_Detalle` y `Ver_Utilidades_Abonos_Credito_Detalle`, ambos en `SCRIPT_RETENCION_TARJETA_COMPLETO.sql`).

1. **SQL** (script `UPDATE_Utilidades_Filtro_Vendedor.sql`): agregar `@Vendedor INT = NULL` a los dos SP. Filtrar por `ft.ID_Vendedor = COALESCE(@Vendedor, ft.ID_Vendedor)` en **todos** los bloques (equipos, accesorios, reparaciones, desbloqueos, abonos de crédito, crédito saldado). Con `NULL` el resultado debe ser idéntico al actual.
   - Abonos de crédito: se cuentan para el **vendedor de la factura** (`ft.ID_Vendedor`), no para el usuario que cobró el abono.
2. **API**: parámetro opcional `vendedor` en `GetUtilidades`, `GetUtilidadesAsync` y `GetDetalleAbonos`; 0 o vacío → `NULL`.
3. **Front**: combo **Vendedor** junto a Sucursal, con la opción "Todos" por defecto. Usar el combo que ya existe (`Catalogos/Vendedores_Combo`, el mismo de Consulta de facturas). Al cambiarlo se recalcula todo (resumen, gráficos, tabla por categoría y detalle de abonos). Sin botones nuevos.
- Aceptación: (a) "Todos" da los mismos números que hoy; (b) la suma de las utilidades de cada vendedor es igual al total con "Todos"; (c) el detalle de abonos respeta el filtro; (d) compila.

## Tarea 2 – Facturación a crédito: tipo de pago del abono inicial
> **Decidido (30/11/2026):** por ahora no se modifican SP. Se oculta el campo Abono en Facturación (escritorio y móvil) y la factura a crédito se envía siempre con abono 0; el abono se registra después en Cuentas por cobrar, que ya pide tipo de pago y calcula la retención. La propuesta de abajo queda para más adelante (incluye la pérdida de centavos por `(int)request.Abono` en `FacturacionController.cs:85`).

Hoy, en una factura a crédito, el campo **Abono** (`facturacion-registro.component.html` ~379 y ~418, `agregarAbono()` ~736 del `.ts`) envía solo el monto (`facturas_Insert @Abono`, `AccesoDatos` ~2653). No se sabe con qué se pagó, así que no cuadra en caja ni calcula retención si fue con tarjeta.

1. **Analista, antes de programar:** sacar de la base de pruebas la definición de `facturas_Insert` y de `Procesar_PreFactura` (prefactura a crédito con abono, ~4575 de `AccesoDatos`) y responder: ¿el abono inicial se guarda en `Historio_Pagos`? ¿con qué `ID_Tipo_Pagos`? ¿lo ven el cierre de caja y Utilidades? La solución depende de eso.
2. **Front:** cuando la factura es a crédito y el abono es mayor que 0, mostrar al lado un combo **Tipo de pago del abono** (obligatorio). Mismas opciones que "Saldar" en Cuentas por cobrar (commit 7c6ddf3): sin Crédito ni Mixto. Si el abono es 0, el combo no aparece. No dejar guardar sin tipo de pago, con aviso junto al campo.
3. **API y SQL:** recibir `IdTipoPagoAbono` y guardar el abono inicial en `Historio_Pagos` con ese tipo de pago, igual que un abono de Cuentas por cobrar, y luego `Abono_Calcular_Retencion_Tarjeta` si es tarjeta. Sin duplicar el abono si el SP ya lo inserta. Aplicar en factura directa y en prefactura (Caja).
4. Facturas viejas: no se tocan.
- Aceptación: (a) factura a crédito con abono en efectivo queda en `Historio_Pagos` con ese tipo de pago y sale en el cierre de caja; (b) con tarjeta calcula la retención; (c) sin abono, nada cambia; (d) el saldo pendiente en Cuentas por cobrar es el mismo de hoy; (e) compila.

## Tarea 3 – Registro de equipos: lista agrupada por modelo
Hoy la tabla "Equipos agregados" (`equipo-registro.component.html` ~222–263) muestra una fila por equipo y crece mucho en lotes grandes.

1. Por defecto, la lista se muestra **agrupada**: una fila por **modelo + configuración** (en laptops) con cantidad, precio por mayor / detalle y costo (si tiene `EQP_VER_COSTO`). Agrupar también por configuración ayuda a ver, sin abrir el detalle, si en un lote quedó una laptop con distinta memoria o disco.
2. Cada grupo se despliega (clic en la fila o en un icono con `aria-label` "Ver equipos") y muestra sus equipos con IMEI y el botón eliminar de hoy.
3. Un solo interruptor "Ver detalle" arriba de la tabla muestra todo desplegado (la lista plana de hoy). Recordar la elección solo mientras esté abierta la pantalla.
4. El contador del título, el reporte impreso y eliminar un equipo siguen funcionando igual. Si se elimina el último equipo de un grupo, el grupo desaparece.
5. Solo front; sin cambios de API ni SQL.
- Aceptación: (a) 20 equipos del mismo modelo y configuración se ven en una fila "×20"; (b) una laptop con otra configuración aparece en su propio grupo; (c) se puede desplegar un grupo y eliminar un equipo; (d) en celular se lee bien; (e) compila.

## Entrega de cada tarea
1. Archivos creados o modificados. 2. Scripts SQL y en qué bases van (primero pruebas; luego principal y espejo). 3. Cómo probar. 4. Supuestos o dudas. 5. Confirmar la rama. 6. **No continuar** sin aprobación.
