# Plan – Cotización con artículos libres (no vinculados al inventario)

Objetivo: en la cotización, si el artículo no existe en el inventario, el usuario escribe la descripción y la cotiza igual, con su cantidad y precio.
Rama: la que indique el usuario; `ventura` no se toca sin su autorización. **Una parte a la vez; entregar y esperar aprobación.** Sin pantallas ni botones nuevos.

## Cómo está hoy (revisado en `ventura`)
- `Cotizacion/cotizacion-list/cotizacion-list.component.html` (~23 y ~76): el artículo es un `ng-select` sobre los accesorios del almacén, con `[addTag]="addArticuloByImei"`. Lo que se escribe y no está en la lista **solo se busca como IMEI**; si no es un equipo disponible, sale "El imei … no es válido o ya se vendió" y no se agrega.
- El precio está en solo lectura mientras no haya artículo elegido.
- SP `Detalle_Cotizacion_Insert` (`UPDATE_Detalle_Cotizacion_Insert_Sucursal.sql`): solo inserta si `@ID_Tipo` es 1 (equipo) o 2 (accesorio). **Cualquier otro tipo se descarta sin error.**
- La reimpresión ya usa la descripción guardada en `Detalle_Cotizacion` (`CREATE_Cotizacion_Reimpresion_Consulta.sql`), así que un artículo libre se imprimiría bien.

## Parte 1 – SQL
1. Tipo de artículo nuevo para "libre". El analista confirma qué valores de `ID_Tipo` existen hoy (1 equipo, 2 accesorio, 3–4 reparación, 5 desbloqueo) y propone el del libre (por ejemplo 6).
2. `Detalle_Cotizacion_Insert`: nuevo bloque para el tipo libre que inserta en `Detalle_Cotizacion` con la descripción escrita, `ID_Equipo` vacío (o `'LIBRE'`), sin tocar `Equipos_Historico` ni `Accesorios_Historico` ni inventario. Script idempotente; principal y espejo.
3. Revisar que la consulta, la reimpresión y la cancelación de cotizaciones no fallen ni filtren por tipo con una línea libre.
- **Hecho (rama `cotizacion-libre`, 04/12/2026), pendiente de aprobación:** `SCRIPT_COTIZACION_LIBRE.sql`.
  - Tipo **6 "Libre"** en `Tipos_Cata` (FK desde `Detalle_Cotizacion`). Las 12 bases tienen solo 1–4; el 5 se evita porque el código ya lo trata como desbloqueo.
  - Bloque `IF @ID_Tipo = 6` en `Detalle_Cotizacion_Insert`: `ID_Equipo = 'LIBRE'`, descripción obligatoria, garantía 0 → 1, sin históricos ni inventario. Bloques 1 y 2 idénticos a producción.
  - Consulta, reimpresión y cancelación: sin cambios (no filtran por tipo). Pendiente en Parte 2: `ReportCotizacion.cshtml` imprime `IdEquipo` ("LIBRE").

## Parte 2 – API
1. Aceptar el tipo libre en el DTO de detalle de cotización y pasarlo al SP.
2. Validar: descripción obligatoria (máximo 100 caracteres, el largo de la columna), cantidad > 0, precio ≥ 0.
3. **No** permitir que un artículo libre llegue a una **factura** (si en algún flujo se convierte una cotización a factura, rechazarlo con un mensaje claro).
- **Hecho (rama `cotizacion-libre`, 04/12/2026), pendiente de aprobación:**
  - `Model/ArticuloLibre.cs`: constantes (tipo 6, código `LIBRE`, 100 caracteres), validación de líneas libres y rechazo en factura.
  - `ReportCotizacion`: valida descripción (obligatoria, ≤ 100), cantidad > 0 y precio ≥ 0 solo en líneas libres → 400 con el mensaje; normaliza el código a `LIBRE` (impresión y reimpresión iguales). El DTO `Articulo` no cambia: ya trae `IdTipo`.
  - Rechazo en factura: `RptFactura` (400), `PostFacturaConPagos` y `InsertarPreDetalleFactura` (prefactura) antes de abrir la conexión. No hay conversión de cotización a factura en SQL.

## Parte 3 – Front
1. En el `ng-select` del artículo: si lo escrito no es un accesorio de la lista ni un IMEI disponible, en vez del error ofrecer **"Agregar «texto» como artículo libre"** (con `addTag`; sin botón nuevo).
2. La línea libre queda con la descripción escrita, el precio **editable** (sin regla de costo, porque no hay costo) e ITBIS calculado igual que las demás líneas.
3. Distinguirla con una marca discreta ("libre") en la línea y en la vista previa.
4. Igual en escritorio y en celular.
- **Hecho (rama `cotizacion-libre` del front, 04/12/2026), pendiente de aprobación:** `cotizacion-list` (.ts/.html) y `catalogos.service.ts`.
  - Texto con espacios → opción «Agregar "texto" como artículo libre». Una sola palabra → se busca como IMEI/serial (sin aviso global) y, si no existe, queda libre. Solo dígitos (≥ 10) → se sigue tratando como IMEI y avisa si no está disponible.
  - Línea libre: tipo 6, descripción tal como se escribió (≤ 100), precio editable desde 0, sin regla de costo ni aviso de existencia; ITBIS igual que las demás. Marca "libre" en la línea (escritorio y celular); en el PDF el código sale `LIBRE`.
  - El libre no entra a la lista de accesorios (no aparece en otros renglones). Arreglado de paso: la búsqueda por IMEI no existente dejaba la promesa sin resolver.
- Aceptación: (a) cotizar un artículo que no existe, con descripción, cantidad y precio; (b) mezclarlo con equipos y accesorios del inventario; (c) la cotización se guarda, se consulta y se reimprime con la descripción escrita; (d) el inventario no cambia; (e) compila.

## Entrega de cada parte
1. Archivos y SP modificados. 2. Scripts y en qué bases van (primero pruebas; luego principal y espejo). 3. Cómo probar. 4. Supuestos o dudas. 5. Confirmar la rama. 6. **No continuar** sin aprobación.
