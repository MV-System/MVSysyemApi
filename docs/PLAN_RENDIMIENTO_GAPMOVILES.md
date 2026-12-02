# Plan – Rendimiento del sistema (empezando por GAPMOVILES)

Objetivo: que las consultas respondan rápido en la empresa con más datos (GAPMOVILES; su principal es **GAPMOVILES_E**) sin cambiar lo que muestran.
Rama: la que indique el usuario; `ventura` y producción no se tocan sin su autorización. **Una tarea a la vez; entregar y esperar aprobación antes de seguir.**
Agentes: `analista` revisa cada tarea antes de empezar, `explorador` ubica el código y `programador` hace el cambio.
Regla: **medir antes y después**. Ningún cambio se da por bueno sin comparar tiempos con los mismos filtros y **el mismo resultado** (mismas filas, totales y orden).
Los SP parten de la versión de la rama `utilidades-vendedor` (`SCRIPT_VENDEDOR_ABONO_INICIAL_COMPLETO.sql` para Utilidades; `UPDATE_Proc_Equipo_*` para equipos), que ya está aplicada en todas las bases: conservar el filtro `@Vendedor` y la retención por tarjeta.

---

## ✅ Fase 0 – Diagnóstico (01/12/2026, GAPMOVILES_E, solo lectura)
- **Nivel de la base: Basic (5 DTU)**, 131 MB. Promedio de CPU bajo (2.9 % la última hora), pero **sube al 100 %** cuando corre una consulta pesada; las consultas lentas pasan el tiempo **esperando turno de CPU** (Query Store: espera "CPU" muy superior a su CPU real).
- Tiempos medidos en el navegador: **Dashboard 31–33 s** (lanza Utilidades, Disponibles y Vendidos a la vez), **Utilidades 10–12 s**, **Equipos disponibles 8.9 s**. El resto del sistema, menos de 1.2 s.
- Query Store, últimas 24 h:

| SP | Ejec. | Prom. | Máx. | CPU real prom. | Lecturas prom. |
|---|---|---|---|---|---|
| Ver_Utilidades_Abonos_Credito_Detalle | 40 | 15.8 s | 30.2 s | 0.70 s | 59,722 |
| Proc_Equipo_Consulta_Vendidos | 14 | 14.7 s | 30.1 s | 0.49 s | 11,646 |
| Ver_Utilidades_Precio_Detalle | 45 | 7.4 s | 21.2 s | 0.22 s | 15,458 |
| Proc_Equipo_Disponible_Consulta | 48 | 5.2 s | 23.3 s | 0.22 s | 45,967 |
| fn_Equipo_Configuracion_Texto | **~98,000** | — | — | — | — |

- Conclusión: **primero optimizar estos 4 SP**, empezando por la configuración de laptop (Tarea 1.0) (bajan la carga y caben mejor en Basic). Subir de nivel solo si después sigue al 100 % (Fase 4).

## Cómo medir cada tarea (antes y después, en la base de pruebas con datos copiados de GAPMOVILES_E si es posible)
- `SET STATISTICS IO, TIME ON;` y ejecutar el SP con los mismos parámetros (mes actual, sucursal NULL y una sucursal, vendedor NULL y uno).
- Guardar las lecturas lógicas por tabla y el tiempo de CPU. Comparar el resultado completo antes y después (por ejemplo con `EXCEPT` en ambos sentidos sobre tablas temporales): debe dar **0 diferencias**.

---

## Fase 1 – Optimizar los 4 SP (una tarea a la vez, en este orden; de lo más simple a lo más complejo)

### ✅ Tarea 1.0 – Configuración de laptop: solo en la página y solo si es laptop (lo más simple)
La mayoría de los equipos son teléfonos, sin configuración, pero hoy `dbo.fn_Equipo_Configuracion_Texto(E.Imei)` se calcula para **todos** los equipos de la consulta y **antes de paginar** (~98,000 llamadas al día en GAPMOVILES).
En `Proc_Equipo_Disponible_Consulta` (~línea 95) y `Proc_Equipo_Consulta_Vendidos` (~88):
1. **Solo para la página:** sacar la función del `#Temporal` / de la consulta que arma todas las filas y calcularla en el `SELECT` final, después de `OFFSET` / filtro por `RowNum`.
2. **Solo si es laptop:** `Configuracion = CASE WHEN M.ID_Grupo = @ID_Grupo_Laptops THEN dbo.fn_Equipo_Configuracion_Texto(E.Imei) END`, con `@ID_Grupo_Laptops` leído una vez al inicio (`SELECT TOP 1 ID_Grupo FROM Grupos_Cata WHERE Descripcion = 'Laptops'`, como en los SP de laptops). Para teléfonos devuelve `NULL`, igual que hoy.
3. Nada más en esta tarea: no tocar uniones, fechas ni filtros (eso va en 1.2 y 1.4).
- Aceptación: mismo resultado (la configuración de cada laptop igual, teléfonos sin configuración); medir antes y después; en Query Store, las llamadas a la función bajan de miles a como máximo el tamaño de la página por consulta.


### ✅ Tarea 1.1 – `Ver_Utilidades_Abonos_Credito_Detalle` (el más lento)
Causas en el código:
1. `Historio_Pagos.Numero_factura` es texto y se une con `TRY_CONVERT(INT, hp.Numero_factura) = ft.Numero_Factura`, en la unión principal **y en dos `OUTER APPLY`** (`saldoActual` y `retFactura`). Así SQL no puede usar índices y **recorre `Historio_Pagos` por cada fila del resultado**.
2. `OUTER APPLY costo` une el detalle con `df.LiteralF = ft.literal + CONVERT(VARCHAR(10), ft.Numero_Factura)` (texto concatenado).

Cambios:
- Comparar en el tipo de la columna (`hp.Numero_factura = CONVERT(VARCHAR(20), ft.Numero_Factura)`, ajustando a cómo se guarda) para que el filtro sea indexable. Si hay valores con ceros o espacios que lo impidan, agregar en `Historio_Pagos` una **columna calculada persistida** `Numero_Factura_Int AS TRY_CONVERT(INT, Numero_factura) PERSISTED` e indexarla. El analista revisa los datos y elige.
- Calcular `saldoActual` y `retFactura` **una sola vez por factura** (CTE o tabla temporal con las facturas del período), no por cada abono.
- `costo`: unir por `Numero_Factura` + la columna de literal tal como está guardada, sin concatenar, o una columna calculada persistida si hace falta.
- Índice de apoyo (Fase 2): `Historio_Pagos (Numero_factura o Numero_Factura_Int, Id_Sucursal, id_Cliente_Suplidor, Estado)` con `INCLUDE (Pendiente, Monto_Retencion_Tarjeta, Fecha_registro, Id, Total_Abono)`.
- Aceptación: mismo resultado; lecturas y tiempo muy por debajo de 59,722 / 15.8 s.

### ✅ Tarea 1.2 – `Proc_Equipo_Consulta_Vendidos`
1. Configuración de laptop: ya resuelta en la Tarea 1.0.
2. Unión de detalle y factura por texto concatenado (`ft.Literal + CONVERT(...) = df.literalF`, ~93): mismo criterio que 1.1.
3. Fechas con `CAST(col AS DATE) BETWEEN …` (~115–116): cambiar por `col >= @ini AND col < DATEADD(DAY, 1, @fin)`.
4. `LIKE '%…%'` de suplidor y vendedor (~107–108): solo cuando el parámetro tiene valor.
5. `OPTION (RECOMPILE)` en la consulta principal (muchos parámetros opcionales).
- Aceptación: mismo resultado y paginación; tiempo por debajo de 14.7 s de forma clara.

### ✅ Tarea 1.3 – `Ver_Utilidades_Precio_Detalle`
1. Las uniones `df.literalF = ft.literal + convert(varchar(10), ft.Numero_Factura)` (bloques de reparaciones y otros): mismo criterio que 1.1.
2. El bloque de abonos de crédito usa `Historio_Pagos` con la misma unión por `TRY_CONVERT`: aplicar la solución de 1.1.
3. Cada bloque recorre `Detalle_Facturas` / `Facturas` del período por separado: evaluar leer las facturas del período **una vez** a una tabla temporal y calcular los bloques desde ahí. Solo si el analista confirma que no cambia ningún total.
- Aceptación: mismos totales por categoría (la verificación comentada al final del script debe seguir dando 0); tiempo por debajo de 7.4 s.

### Tarea 1.4 – `Proc_Equipo_Disponible_Consulta`
1. Configuración de laptop: ya resuelta en la Tarea 1.0.
2. `SELECT @TotalInventario = SUM(Costo_Equipo)` y el `#Temporal` completo: revisar si se pueden calcular en una sola pasada.
3. `LIKE '%' + @Suplidor + '%'` sobre nombre + apellido: solo cuando hay valor; `OPTION (RECOMPILE)`.
- Aceptación: mismo resultado, total de inventario y paginación; tiempo por debajo de 5.2 s.

### Tarea 1.5 – Texto de configuración guardado (lo más complejo; al final y solo si la medición lo justifica)
Agregar en `Equipo_Configuracion` la columna `Configuracion_Texto VARCHAR(200) NULL`, actualizada en `Equipo_Configuracion_Recalcular` (registro, cambio de pieza, anulación y corrección ya pasan por ahí: **el analista lo confirma en todos los SP que tocan módulos**). Las consultas hacen `LEFT JOIN Equipo_Configuracion` y leen el texto, sin función; los teléfonos no tienen fila, así que no cuestan casi nada.
- Llenado inicial con un `UPDATE` para las laptops que ya tienen configuración (principal y espejo).
- Aceptación: el texto guardado es igual al que da la función para todas las laptops (consulta de comparación con 0 diferencias) y se mantiene igual después de registrar, cambiar pieza, anular y corregir.

## ✅ Fase 2 – Índices de apoyo
Solo los que pidan las tareas de la Fase 1, comprobados con el plan de ejecución. Script idempotente (`IF NOT EXISTS`), **de noche**, primero pruebas y luego principal **y espejo**. Verificar que facturar no se vuelve más lento.

## Resultado de las fases 1 y 2 (01/12/2026, GAPMOVILES_E)
Aplicado en GAPMOVILES_E y su espejo: tareas 1.0–1.3 (`SCRIPT_RENDIMIENTO_COMPLETO.sql`) y 6 índices (entonces en `SCRIPT_RENDIMIENTO_INDICES.sql`; hoy son la sección 6 de `SCRIPT_RENDIMIENTO_COMPLETO.sql`). **Falta aplicarlo en las demás empresas** (principal y espejo).

| Pantalla (sola) | Antes | Ahora |
|---|---|---|
| Utilidades | 10–12 s | 0.6 s |
| Equipos vendidos | 14.7 s | 2.4 s |
| Equipos disponibles | 8.9 s | 2.3 s (la pantalla la llama 2 veces: 5.2 s) |
| Dashboard | 31–33 s | 10–18 s |

En la base, esos SP ya tardan 0.01–0.6 s y la CPU de la base no pasa de ~78 %. Tareas 1.4 y 1.5 quedan en espera: con lo medido, la base ya no es el cuello de botella.

**Diagnóstico del Dashboard (métricas del App Service, plan B1, 1 núcleo):** el API usa < 3 % de CPU, pero su tiempo de respuesta llega a **10–15 s** justo cuando se abre el Dashboard. Las peticiones esperan dentro del API sin trabajar: típico de **falta de hilos** (acceso a datos síncrono con varias peticiones a la vez) y/o conexiones que no se cierran al fallar. Subir el plan no lo resolvería.
Application Insights no recibe datos (0 muestras): el API no está enviando telemetría.

## Fase 3 – Front (rápido, sin riesgo de datos)
1. **Dashboard:** hoy dispara a la vez 3 `GetUtilidades` (hoy, semana, mes), `GetEquiposVendidos` y `GetEquiposDisponible`. Cargarlos en secuencia o en dos tandas (primero lo visible arriba), mostrando "Cargando…" en cada tarjeta. Revisar si `GetEquiposDisponible` y `GetEquiposVendidos` del Dashboard piden más filas de las que muestran (solo necesita el top 5).
2. **Equipos disponibles:** llama a `GetEquiposDisponible` **dos veces** al abrir. Dejar una sola llamada (probablemente el valor inicial del filtro de sucursal dispara una segunda búsqueda).
3. Revisar las demás pantallas por llamadas duplicadas al entrar o al cambiar un filtro.
- Aceptación: mismos datos en pantalla; en la pestaña Red del navegador, una sola llamada por consulta; Dashboard medido antes y después.

**✅ Hecho (01/12/2026, rama `rendimiento` del front; compila; falta probar en el navegador):**
- **Dashboard:**
  - Primero cargan los dos widgets de arriba (Top modelos y Equipos lentos). Cuando los dos avisan que terminaron, cargan Utilidades del día, la semana y el mes, **una tras otra**. Así hay como máximo 2 consultas a la vez; antes eran 5.
  - Si un widget no avisa en 20 s, las utilidades cargan igual.
  - Cada gráfico muestra "Cargando…" en su tarjeta y "No se pudo cargar" si falla. Un error no detiene las demás tarjetas.
  - Se quitó el bloqueo de pantalla completa del gráfico del mes, que además no se quitaba si había error.
  - Los widgets siguen pidiendo todas las filas (`pageSize=999999`): agrupan por modelo en el navegador y el detalle muestra todos los equipos del modelo. Pedir menos cambiaría los datos; la alternativa es agrupar en el servidor, que requiere cambiar SP.
- **Equipos disponibles:**
  - La "doble llamada" era la página más la consulta completa para el conteo por modelo. Ocurría al abrir y al cambiar filtros.
  - Ahora se pide la consulta completa **una vez** y la página se recorta en el navegador, con el mismo orden y las mismas líneas "Mostrando X al Y" que da el SP.
  - Al cambiar de página o de tamaño se sigue pidiendo solo esa página.
  - Se agregó un aviso de error; antes el indicador de carga se quedaba girando.
- **Utilidades:** al cambiar la sucursal se llamaba dos veces, por `(change)` y por `valueChanges`. Se quitó el `(change)`.

**Pendientes encontrados en la revisión de las demás pantallas (sin trabajar; el usuario confirma cuáles se hacen):**

| # | Dónde | Problema | Impacto | Arreglo propuesto |
|---|---|---|---|---|
| a ✅ | `core/interceptors/error-handler-interceptor.ts:16,24` | Todo GET que falla se reintenta 2 veces, incluso 400/401/500. Una consulta fallida ejecuta el SP 3 veces. | Alto | Reintentar solo en error de red (status 0) o 502/503/504, una vez |
| b ✅ | Equipos vendidos, campo IMEI (`equipo-consulta-vendido.component.html:289`, `.ts:383-400`) | `(keyup)` consulta el SP completo en **cada tecla** (también Tab y flechas), sin espera y sin cancelar la consulta anterior | Alto | Esperar 400–500 ms sin teclear, no repetir si el IMEI no cambió y cancelar la consulta anterior |
| c ✅ | Equipos vendidos, campo teléfono (`.html:280`, `.ts:335-348`) | Teclear letras con 0 dígitos consulta en cada tecla; Enter puede consultar dos veces (`keyup` y `search`) | Alto | No consultar si los dígitos no cambiaron; un solo disparador para Enter |
| d ✅ | Utilidades, modal de abonos (`utilidades.component.ts:183-190`) | Vuelve a pedir el detalle que ya cargó `cargarGananciaAbonos` | Medio-bajo | Reusar `abonosResumen` si es del mismo filtro |
| e | Registro de factura (`facturacion-registro.component.html:469`) | El modal de cliente está siempre creado (se oculta con CSS) y carga 3 catálogos al abrir la pantalla | Medio-bajo | Crear el modal solo al abrirlo (`*ngIf`) o cargar los catálogos al abrir |
| f ✅ | Equipos vendidos, Utilidades, Reparaciones, Facturación consulta, Pre-facturas | No cancelan la consulta anterior al cambiar un filtro; una respuesta lenta puede pisar a la nueva | Medio | Cancelar la suscripción anterior antes de cada consulta |
| g ✅ | `core/services/uso-sistema.service.ts:77-79` | La suscripción al router no se cancela en `detener()`: tras salir y entrar sin recargar se acumulan registros por navegación | Bajo | Guardar la suscripción y cancelarla en `detener()` |
| h ✅ | Avisos (`home/novedades/novedades.component.ts:25-27`) | Consulta cada 45 s aunque la pestaña esté oculta | Bajo | Pausar cuando la pestaña no está visible |
| i ✅ | Pre-facturas consulta (`caja-lista.component.ts:228-237`) | Temporizador de búsqueda sin limpiar al salir (no tiene `ngOnDestroy`) | Bajo | Limpiar en `ngOnDestroy` |
| j ✅ | Equipos disponibles, Equipos vendidos y Cuentas por cobrar, vista **móvil** | Los campos de texto (IMEI, teléfono, suplidor…) no tienen botón de búsqueda (lupa) visible: en el celular no hay Enter cómodo | Usabilidad | Agregar la lupa dentro del campo, en los que no la tengan, que lance la misma búsqueda que Enter (sin consultas extra) |

✅ **Widgets del Dashboard agrupados en la base (01/12/2026, ramas `rendimiento`; compila; falta aplicar el script y probar):**
- **Antes:** "Top modelos más vendidos" y "Equipos con más tiempo en inventario" pedían todos los equipos (`pageSize=999999`) y agrupaban en el navegador.
- **Script:** sección 5 de `SCRIPT_RENDIMIENTO_COMPLETO.sql`, con 4 SP: `Proc_Dashboard_Top_Modelos` y `Proc_Dashboard_Equipos_Lentos` devuelven solo el top ya agrupado; `..._Detalle` devuelven los equipos de un modelo y se piden solo al abrir el detalle.
- **Regla de cálculo:** la misma que tenía el front:
  - el grupo es la descripción exacta del modelo (distingue mayúsculas y espacios);
  - las fechas se cuentan al segundo;
  - los días de rotación tienen mínimo 0 y los días en inventario se cuentan hasta la hora local del navegador (se envía como `ahora`);
  - el promedio se redondea como `Math.round`;
  - en los empates se mantiene el orden de aparición.
  El ranking, el margen, la velocidad, la categoría y la sugerencia los sigue calculando el front.
- **API:** `Equipos/Dashboard/TopModelos`, `TopModelosDetalle`, `EquiposLentos` y `EquiposLentosDetalle`. Son asíncronos (`OpenAsync`/`ExecuteReaderAsync`), con conexión local y los mismos permisos que los endpoints anteriores.
- **Verificación:** GAPMOVILES principal, solo lectura. Se tomaron las filas crudas, se les aplicó el código del front copiado tal cual (Node) y se comparó con la consulta de los SP nuevos. **Idéntico en el top 25 de los dos widgets**, en valores y en orden:
  - Top modelos: noviembre 2026, 986 equipos vendidos;
  - Equipos lentos: 4,110 equipos disponibles.
- **Orden al desplegar:** primero el script (sección 5), luego el API y luego el front. Sin los SP, los widgets nuevos fallan.

✅ **h hecho (01/12/2026, rama `rendimiento`, compila; falta probar):** avisos y novedades (`home/novedades/novedades.component.ts`). Con la pestaña oculta no se consulta `Avisos/Pendientes`. Al volver a la pestaña se consulta una vez de inmediato y se retoma el ciclo de 45 s. Con la pestaña visible, el comportamiento es el mismo que antes.

✅ **j hecho (01/12/2026, rama `rendimiento`, compila; falta probar en el celular):**
- **Equipos disponibles:** la vista móvil ya tenía la lupa en el IMEI; sin cambios.
- **Equipos vendidos, vista móvil:** se agregó la lupa en el teléfono y en el IMEI. Hace lo mismo que Enter y no repite la búsqueda si el valor no cambió. Los campos tienen `enterkeyhint="search"` y `aria-label`.
- **Cuentas por cobrar:** lupa dentro del campo "Nombre o teléfono", visible solo en el móvil (< 768 px). Hace lo mismo que Enter: busca sin el filtro de fechas, como antes. Enter ya no envía además el formulario, así que hace una sola búsqueda.

✅ **d, g e i hechos (01/12/2026, rama `rendimiento`, compila; falta probar en el navegador):**
- **d.** Utilidades: el modal de abonos reutiliza los abonos que ya cargó el resumen **si son del mismo filtro**; si el filtro cambió, los vuelve a pedir como antes. La carga del resumen también cancela la anterior.
- **g.** Uso del sistema: la suscripción al router se guarda y se cancela en `detener()`. Ya no se acumula al salir y volver a entrar sin recargar.
- **i.** Pre-facturas consulta: `ngOnDestroy` limpia el temporizador de búsqueda y cancela la consulta en curso.

✅ **a, b, c y f hechos (01/12/2026, rama `rendimiento`, compila; falta probar en el navegador):**
- **a.** El interceptor reintenta una sola vez y solo si hay error de red (0) o 502/503/504. Nunca en 400/401/403/404/500.
- **b.** En Equipos vendidos, el campo IMEI espera 450 ms sin teclear (Enter busca de inmediato), ignora Tab, flechas y Shift, y no consulta si el valor no cambió.
- **c.** En Equipos vendidos, el teléfono no consulta si los dígitos no cambiaron. Enter lo maneja solo `keyup`; el evento `search` solo actúa cuando se vacía el campo con la X del navegador.
- **f.** Se cancela la consulta anterior en:
  - Equipos vendidos;
  - Utilidades: la carga inicial y la búsqueda;
  - Reparaciones;
  - Consulta de facturas;
  - Pre-facturas: búsqueda y recarga. `cargarPreFacturasConAjustePago` no se tocó porque ajusta el pago mixto.

✅ **Error corregido (01/12/2026, rama `rendimiento`):** en Cuentas por cobrar, `onPageSizeChange` y `pageChanged` recargaban con filtros vacíos. Ahora llaman a `obtenerClientes()`, que usa las fechas y el criterio activos y recalcula el total pendiente.

## Fase 4 – API: que las peticiones no hagan cola
**4.1 Cambio pequeño (confirma el diagnóstico):**
1. En `Program.cs`, subir el mínimo de hilos al arrancar (`ThreadPool.SetMinThreads`, por ejemplo 50 de trabajo y 50 de E/S; el analista propone el valor y lo justifica).
2. En `AccesoDatos`, los métodos que usan Dashboard, Utilidades, Equipos disponibles y Equipos vendidos (`GetUtilidades`, `GetUtilidadesAsync`, `GetDetalleAbonosUtilidades`, `GetEquiposDisponible…`, `GetEquiposVendidos…`): conexión con `using` (o `try/finally` con `Close`) para que **siempre** se cierre aunque haya error. Hoy hacen `cn.Open()` y solo cierran si todo sale bien.
- Aceptación: mismas respuestas; Dashboard medido antes y después; en Azure (App Service → Métricas → Response Time Max) los picos de 10–15 s deben bajar.

**✅ Hecho (01/12/2026, rama `itbis-cambio-precio`, compila; falta probar y medir):**
- `Program.cs`: `ThreadPool.SetMinThreads` con **30 de trabajo y 30 de E/S**, configurable sin recompilar (`Rendimiento:MinHilosTrabajo` / `Rendimiento:MinHilosES`, por defecto 30). Justificación del analista:
  - el acceso a datos es síncrono y el plan tiene 1 núcleo, así que con el mínimo por defecto el pool agrega solo ~1 hilo cada 0.5 s;
  - el Dashboard lanza ~6 consultas a la vez;
  - 30 es el límite de trabajadores concurrentes de Azure SQL Basic: con más hilos, la base rechazaría consultas (error 10928) en vez de ponerlas en cola;
  - es un mínimo, no un tope.
- `AccesoDatos.GetEquiposDisponible` y `GetEquiposVendidos`: conexión local con `using`, que se cierra aunque haya error. Antes usaban la conexión compartida de la clase (campo `cn`) y la dejaban abierta si fallaban. El campo no se tocó, porque lo usan los demás métodos.
- `GetUtilidades` y `GetDetalleAbonosUtilidades` ya cerraban con `using`: sin cambios. `GetUtilidadesAsync` no lo usa el front: queda para la 4.2.
- `GetEquiposDisponible` ejecutaba el SP **dos veces** por llamada (`ExecuteNonQuery()` + `Fill()`). Se quitó el `ExecuteNonQuery()` (autorizado; el SP es de solo lectura).
- Pendiente de revisar: si la `StringCon` de las empresas (SEGURIDAD) trae `Max Pool Size` o `Connect Timeout` distintos de los por defecto (100 conexiones / 15 s). La espera por defecto de 15 s coincide con los picos observados.

**4.2 Cambio de fondo (después de 4.1):**
1. Pasar a asíncronos (`async`/`await` con `OpenAsync`, `ExecuteReaderAsync`) los métodos de datos y los endpoints de esas pantallas, de punta a punta (controlador → negocio → `AccesoDatos`), sin `Task.Run` ni `.Result`.
2. Revisar el resto de `AccesoDatos` para cerrar conexiones con `using` en todos los métodos (puede hacerse por partes).
- Aceptación: mismas respuestas; tiempos con 5 peticiones simultáneas parecidos a los de una sola.

**✅ 4.2, parte 1 hecha (01/12/2026, rama `rendimiento`, compila; falta probar):**
- **Asíncrono de punta a punta** (controlador → negocio → `AccesoDatos`, con `OpenAsync`/`ExecuteReaderAsync`, sin `Task.Run` ni `.Result`) en:
  - `Equipos/GetEquiposDisponible` y `GetEquiposVendidos`;
  - los reportes PDF de esas dos pantallas (`EquipoReporte`);
  - `Utilidades/GetUtilidades`, `GetUtilidadesAsync` (ya no usa `Task.Run`) y `GetDetalleAbonos`;
  - los 4 endpoints nuevos del Dashboard.
- Se quitaron las versiones síncronas de esos métodos para que no queden duplicadas.
- Un solo ayudante, `ConsultarSpAsync`: conexión local con `using` y la tabla llena igual que `SqlDataAdapter.Fill` (columnas solo con nombre y tipo).
- Mismos parámetros que antes, incluido `@Sucursal` sin enviar cuando es null en Utilidades. Mismas respuestas.

**4.2, parte 2, pendiente: `using` en el resto de `AccesoDatos`.**
- 115 métodos usan la conexión compartida de la clase (campo `cn`, `cn.Open()` y `cn.Close()` solo si todo sale bien). 6 usan transacción.
- **No se puede resolver de una vez** haciendo `AccesoDatos` `IDisposable`: al **procesar** una pre-factura (convertirla en factura), el envío de esa factura a la DGII (`PreFacturasController.EnviarFacturaADGIEnBackground`, `Task.Run` después de responder) usa `FacEDGIService` → `IAccesoDatos` cuando la petición ya terminó. Cerrar la conexión al final de la petición cortaría ese envío.
- **Regla de negocio (anotada por el usuario, 01/12/2026):** una pre-factura **nunca** viaja a la DGII. Solo va cuando se procesa y se convierte en factura. Revisado: hoy el envío solo ocurre en `POST PreFacturas/{id}/procesar` y con el número de factura nuevo. Crear, editar, anular o rebajar una pre-factura no envía nada. Cualquier cambio en esta zona debe respetarlo.
- Hay que hacerlo método por método (conexión local `using var cn = new SqlConnection(_connectionStrings)`), **por módulos**, y probar cada uno. Orden propuesto:
  1. consultas de solo lectura (catálogos, listados);
  2. registro y anulación sin transacción;
  3. métodos con transacción;
  4. métodos que usa `FacEDGIService`.

**4.3 Telemetría (opcional):** conectar el API a Application Insights para ver tiempo por operación y dependencias (SQL) sin tener que medir a mano. La cadena de conexión va como variable del App Service, nunca en el repositorio.

## Fase 5 – Capacidad en Azure (solo si sigue lento)
Con lo medido hoy **no hace falta**: la base y el API tienen CPU de sobra fuera de picos. Volver a evaluar después de las fases 3 y 4.

## Fase 6 – Llevar a las demás empresas
Cuando GAPMOVILES esté validado, correr **una sola vez** `SCRIPT_RENDIMIENTO_COMPLETO.sql` en principal y espejo de todas las bases. Es un solo script: SP en las secciones 1 a 5 e índices en la sección 6. Si la base todavía no tiene los índices, correrlo de noche. Al final del script hay una "verificación general" comentada que debe dar Faltan = 0 (8 SP y 6 índices). Orden al desplegar: script, luego API, luego front.

**✅ Aplicado (02/12/2026):** el usuario corrió el script único en las 12 bases (principal y espejo de GAPMOVILES, BESTPHONE_STORE, TECNOSTYLE, DATAMOVIL, VISIONTECH y SOLUSHOP_TECHNOLOGY). Se verificó con la consola, solo lectura: las 12 tienen los 8 SP en su versión nueva y los 6 índices. En GAPMOVILES hubo que correrlo una segunda vez porque le faltaban los SP del Dashboard. Falta publicar el API y el front desde `ventura`.

## Entrega de cada tarea
1. SP modificado y script (`CREATE OR ALTER`, idempotente). 2. Lecturas y tiempos **antes y después** con los mismos parámetros. 3. Prueba de que el resultado es idéntico. 4. En qué bases va (primero pruebas; luego principal y espejo de todas las empresas). 5. Supuestos o dudas. 6. **No continuar** sin aprobación.
