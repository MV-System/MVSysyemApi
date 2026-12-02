-- ============================================================
-- SCRIPT_RENDIMIENTO_COMPLETO.sql
-- Plan de rendimiento (docs/PLAN_RENDIMIENTO_GAPMOVILES.md). Este archivo acumula los SP de todas las tareas.
-- UN SOLO SCRIPT con todas las mejoras de base de datos del plan: SP (secciones 1 a 5) e indices (seccion 6).
-- Se corre UNA vez en cada base (principal y espejo de cada empresa). En Azure no hay USE: conectar SSMS a cada
-- base y ejecutar el archivo completo. Al inicio imprime el nombre de la base en Mensajes para confirmar.
-- Idempotente: se puede volver a correr sin romper nada (CREATE OR ALTER; indices con IF NOT EXISTS).
-- Si en esa base los indices todavia no existen, correrlo de noche (ver seccion 6).
-- Orden al desplegar: este script -> API -> front (sin la seccion 5 los widgets del Dashboard fallan).
--
-- Secciones:
--   1) Proc_Equipo_Disponible_Consulta  (Tarea 1.0: configuracion de laptop solo en la pagina y solo si es laptop)
--   2) Proc_Equipo_Consulta_Vendidos    (Tareas 1.0 y 1.2: configuracion; union sin concatenar, fechas, RECOMPILE)
--   3) Ver_Utilidades_Abonos_Credito_Detalle  (Tarea 1.1: Historio_Pagos y Detalle_Facturas se leen una vez)
--   4) Ver_Utilidades_Precio_Detalle  (Tarea 1.3: Facturas y Detalle_Facturas se leen una vez)
--   5) SP del Dashboard: Proc_Dashboard_Top_Modelos(_Detalle) y Proc_Dashboard_Equipos_Lentos(_Detalle) (Fase 3, tarea 3)
--   6) Indices de apoyo (Fase 2): 6 indices no clustered en Detalle_Facturas, Historio_Pagos, Facturas y Equipos
--   V) Verificaciones de solo lectura (COMENTADAS), correr en SSMS ANTES de aplicar:
--        V.1) Tareas 1.0 y 1.2 (secciones 1 y 2)
--        V.2) Tarea 1.1 (seccion 3)
--        V.3) Tarea 1.3 (seccion 4)
-- Fecha: 2026-12-01 (indices incorporados el 2026-12-02)
-- ============================================================
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
PRINT 'Base: ' + DB_NAME() + '  (' + CONVERT(VARCHAR(19), GETDATE(), 120) + ')';
GO

-- ============================================================
-- SECCION 1: dbo.Proc_Equipo_Disponible_Consulta
-- Parte de UPDATE_Proc_Equipo_Disponible_Consulta_Marca.sql (version vigente). Solo cambia la Configuracion.
-- ============================================================
CREATE OR ALTER PROCEDURE [dbo].[Proc_Equipo_Disponible_Consulta]
    @PageIndex INT,
    @PageSize INT,
    @Almacen INT = 0,
    @Suplidor VARCHAR(60) = '',
    @Imei VARCHAR(60) = '',
    @ID_Modelo INT = 0,
    @Grupo INT = NULL,
    @ID_Marca INT = NULL,
    @Fecha_Inicio DATETIME = '',
    @Fecha_Final DATETIME = ''
AS
BEGIN
    DECLARE @FechaI DATETIME, @FechaF DATETIME

    SET @FechaI = @Fecha_Inicio
    SET @FechaF = @Fecha_Final

    IF @Almacen = 4
        SET @Almacen = 0;
    ELSE
        SET @Almacen = (SELECT Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen);

    DECLARE @FIni INT, @FFin INT

    SET @FIni = YEAR(@FechaI) * 10000 + MONTH(@FechaI) * 100 + DAY(@FechaI)
    SET @FFin = YEAR(@FechaF) * 10000 + MONTH(@FechaF) * 100 + DAY(@FechaF)
    DECLARE @PageIni INT, @PageEnd INT, @Linea INT

    -- Rendimiento: grupo Laptops leido una sola vez (la configuracion solo aplica a laptops)
    DECLARE @ID_Grupo_Laptops INT = (SELECT TOP 1 ID_Grupo FROM dbo.Grupos_Cata WHERE Descripcion = 'Laptops');

    SET @PageIni = 0;
    SET @PageEnd = 0;

    SET @PageIndex = CASE WHEN @PageIndex = 0 THEN 1 ELSE @PageIndex END;
    SET @PageEnd = (@PageIndex * @PageSize);
    SET @PageIni = (@PageEnd - @PageSize);

    -- Suma total inventario
    DECLARE @TotalInventario MONEY;
    SELECT @TotalInventario = SUM(Costo_Equipo)
      FROM Equipos E
      INNER JOIN Modelos AS M ON E.ID_Modelo = M.ID_Modelo
      LEFT JOIN dbo.Suplidores AS su ON su.id_suplidor = E.ID_Suplidor
      LEFT JOIN contactos AS CS ON CS.id_contacto = su.id_contacto
      WHERE (CS.Nombres = '' OR CS.Nombres + ' ' + CS.Apellidos LIKE '%' + @Suplidor + '%')
        AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
        AND ((@ID_Modelo = 0) OR (E.ID_Modelo = @ID_Modelo))
        AND (@Grupo IS NULL OR M.ID_Grupo = @Grupo)
        AND (@ID_Marca IS NULL OR M.ID_Marca = @ID_Marca)
        AND ((@Fecha_Inicio = '' AND @Fecha_Final = '') OR (YEAR(E.Fecha_registro) * 10000 + MONTH(E.Fecha_registro) * 100 + DAY(E.Fecha_registro)) BETWEEN @FIni AND @FFin)
        AND E.Disponible = 'S';

    SELECT  E.ID_Equipo numero,
            E.Imei,
            M.Descripcion,
            T.Tecnologia_Descripcion AS Tecnologia,
            G.Descripcion_Garantia AS Garantia,
            Es.Descripcion_Estado_Bloqueo AS [Estado Bloqueo],
            E.Precio_Por_Mayor AS [Por Mayor],
            E.Precio_Detalle AS [Al Detalle],
            E.Costo_Equipo AS [Costo],
            E.Comision_Detalle AS [Comision Detalle],
            E.Comision_Por_Mayor AS [Comision Por Mayor],
            E.Desbloqueado,
            E.Disponible,
            E.Nota_Adicional AS Nota,
            AC.Descripcion_Almacen,
            C.Nombres + ' ' + C.Apellidos AS Suplidor,
            S.ID_Suplidor,
            M.ID_Modelo,
            E.ID_Almacen,
            E.Fecha_registro,
            TotalInventario = @TotalInventario,
            M.ID_Grupo,
            ISNULL(GC.Descripcion, '') AS Grupo
            -- Rendimiento: la Configuracion ya no se calcula aqui (todas las filas); se calcula en el SELECT final, solo para la pagina
    INTO #Temporal
    FROM Equipos AS E WITH(NOLOCK)
        JOIN Modelos AS M ON E.ID_Modelo = M.ID_Modelo
        JOIN dbo.Tecnologias_Cata AS T ON E.ID_Tecnologia = T.ID_Tecnologia
        JOIN dbo.Garantias_Cata AS G ON E.ID_Garantia = G.ID_Garantia
        JOIN dbo.Estados_Bloqueos_Cata AS Es ON E.ID_Estado_Bloqueo = Es.ID_Estado_Bloqueo
        LEFT JOIN dbo.Suplidores AS S ON E.ID_Suplidor = S.ID_Suplidor
        JOIN dbo.Almacen_Cata AS AC ON E.ID_Almacen = AC.ID_Almacen
        JOIN Contactos C ON S.ID_Contacto = C.ID_Contacto
        LEFT JOIN dbo.Grupos_Cata AS GC ON M.ID_Grupo = GC.ID_Grupo
    WHERE
        (C.Nombres = '' OR C.Nombres + ' ' + C.Apellidos LIKE '%' + @Suplidor + '%')
        AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
        AND ((@Imei = '') OR (E.Imei = @Imei))
        AND ((@ID_Modelo = 0) OR (E.ID_Modelo = @ID_Modelo))
        AND (@Grupo IS NULL OR M.ID_Grupo = @Grupo)
        AND (@ID_Marca IS NULL OR M.ID_Marca = @ID_Marca)
        AND ((@Fecha_Inicio = '' AND @Fecha_Final = '') OR (YEAR(E.Fecha_registro) * 10000 + MONTH(E.Fecha_registro) * 100 + DAY(E.Fecha_registro)) BETWEEN @FIni AND @FFin)
        AND E.Disponible = 'S'
    ORDER BY M.Descripcion

    -- Registros
    DECLARE @Registros INT
    SET @Registros = (SELECT COUNT(numero) FROM #Temporal);

    IF @PageEnd > @Registros
        SET @PageEnd = @Registros

    SELECT *,
           -- Rendimiento: configuracion solo para las filas de la pagina y solo si el modelo es del grupo Laptops (resto NULL)
           Configuracion = CASE WHEN ID_Grupo = @ID_Grupo_Laptops THEN dbo.fn_Equipo_Configuracion_Texto(Imei) END,
           Linea = @PageIni + 1,
           Ultima_Linea = @PageEnd,
           Cantidad_Registros = @Registros
    FROM #Temporal
    ORDER BY numero
    OFFSET @PageSize * (@PageIndex - 1) ROWS
    FETCH NEXT @PageSize ROWS ONLY OPTION (RECOMPILE);

    DROP TABLE #Temporal
END
GO

-- ============================================================
-- SECCION 2: dbo.Proc_Equipo_Consulta_Vendidos (Tareas 1.0 y 1.2)
-- Parte de UPDATE_Proc_Equipo_Consulta_Vendidos_Configuracion.sql (version vigente). Mismas columnas, orden y paginacion.
--   Tarea 1.0: configuracion solo para la pagina y solo laptops.
--   Tarea 1.2: union detalle-factura sin concatenar (Numero_Factura + letra de LiteralF; la parte numerica se sigue
--              comprobando; verificado: mismas filas en las 6 empresas); fechas col >= dia AND col < dia + 1;
--              LIKE solo con valor + OPTION (RECOMPILE).
-- ============================================================
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE OR ALTER PROCEDURE [dbo].[Proc_Equipo_Consulta_Vendidos]
@PageIndex int,
@PageSize Int,
@Almacen int = 0,
@Imei varchar(30) = '',
@Telefono bigint = 0,
@Suplidor varchar(150) = '',
@Vendedor varchar(150) = '',
@ID_Modelo int = 0,
@Fecha_factura_Inicial datetime = '',
@Fecha_factura_Final datetime = '',
@Fecha_Inicio datetime = '',
@Fecha_Final datetime = ''
AS
BEGIN
    SET NOCOUNT ON;

    SET @PageIndex = CASE WHEN @PageIndex <= 0 THEN 1 ELSE @PageIndex END;

    -- Convertir almacén si es necesario
    IF @Almacen = 4 SET @Almacen = 0;
    IF @Almacen > 0 SET @Almacen = ISNULL((SELECT TOP 1 Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen), 0);

    -- Rendimiento: grupo Laptops leido una sola vez (la configuracion solo aplica a laptops)
    DECLARE @ID_Grupo_Laptops INT = (SELECT TOP 1 ID_Grupo FROM dbo.Grupos_Cata WHERE Descripcion = 'Laptops');

    -- Tarea 1.2: limites de fecha calculados una vez (fin = dia siguiente, exclusivo)
    DECLARE @FFacIni DATETIME = CAST(@Fecha_factura_Inicial AS DATE),
            @FFacFin DATETIME = DATEADD(DAY, 1, CAST(@Fecha_factura_Final AS DATE)),
            @FRegIni DATETIME = CAST(@Fecha_Inicio AS DATE),
            @FRegFin DATETIME = DATEADD(DAY, 1, CAST(@Fecha_Final AS DATE));

    -- Tabla temporal para resultados
    CREATE TABLE #Resultado (
        RowNum INT,
        ID_Equipo INT,
        Imei VARCHAR(50),
        Descripcion VARCHAR(MAX),
        [Por Mayor] DECIMAL(18,2),
        [Al Detalle] DECIMAL(18,2),
        [Costo] DECIMAL(18,2),
        [Precio Vendido] DECIMAL(18,2),
        [Tipo Factura] VARCHAR(100),
        Desb VARCHAR(50),
        Itbis DECIMAL(18,2),
        Nota VARCHAR(MAX),
        Descripcion_Almacen VARCHAR(100),
        Suplidor VARCHAR(MAX),
        Vendedor VARCHAR(MAX),
        cliente VARCHAR(MAX),
        [Fecha facturado] DATETIME,
        Factura VARCHAR(50),
        Fecha_registro DATETIME,
        [Comision Detalle] DECIMAL(18,2),
        [Comision Por Mayor] DECIMAL(18,2),
        Configuracion VARCHAR(100)
    );

    -- CTE para numeración eficiente
    WITH DatosNumerados AS (
        SELECT
            ROW_NUMBER() OVER (ORDER BY ft.fecha_registro DESC, e.Imei ASC) as RowNum,
            E.ID_Equipo,
            e.Imei,
            M.Descripcion,
            E.Precio_Por_Mayor AS [Por Mayor],
            E.Precio_Detalle AS [Al Detalle],
            E.Costo_Equipo AS [Costo],
            df.total AS [Precio Vendido],
            ISNULL(tpc.descripcion_tipo_pagos, '') AS [Tipo Factura],
            ISNULL(E.Desbloqueado, '') AS Desb,
            ISNULL(df.Itbis, 0) AS Itbis,
            ISNULL(e.Nota_Adicional, '') AS Nota,
            ISNULL(al.Descripcion_Almacen, '') AS Descripcion_Almacen,
            ISNULL(cs.Nombres + ' ' + ISNULL(cs.Apellidos, ''), '') AS Suplidor,
            ISNULL(c.Nombres + ' ' + ISNULL(c.Apellidos, ''), '') AS Vendedor,
            ISNULL(NULLIF(LTRIM(RTRIM(co.Nombres + ' ' + ISNULL(co.Apellidos, ''))), ''), 'Cliente no encontrado') AS cliente,
            df.fecha_registro AS [Fecha facturado],
            ft.Numero_Factura AS Factura,
            E.Fecha_registro,
            ISNULL(e.Comision_Detalle, 0) AS [Comision Detalle],
            ISNULL(e.Comision_Por_Mayor, 0) AS [Comision Por Mayor],
            -- Rendimiento: la Configuracion no se calcula aqui (todas las filas); se llena despues solo para la pagina
            CAST(NULL AS VARCHAR(100)) AS Configuracion
        FROM Equipos e WITH(NOLOCK)
        INNER JOIN Modelos M WITH(NOLOCK) ON e.ID_Modelo = M.ID_Modelo
        INNER JOIN Detalle_Facturas df WITH(NOLOCK) ON e.Imei = df.ID_Equipo AND df.estado = 'A' AND df.ID_Tipo = 1
        -- Tarea 1.2: sin concatenar sobre Facturas; LiteralF = Literal (1 letra) + Numero_Factura
        INNER JOIN Facturas ft WITH(NOLOCK) ON ft.Numero_Factura = df.Numero_Factura
                                            AND ft.Literal = LEFT(df.LiteralF, 1)
                                            AND SUBSTRING(df.LiteralF, 2, 10) = CONVERT(VARCHAR(10), df.Numero_Factura)
                                            AND ft.estado = 'A' AND ft.ID_Tipo_Factura <> 3
        INNER JOIN Almacen_Cata al WITH(NOLOCK) ON E.ID_Almacen = al.ID_Almacen
        LEFT JOIN Vendedores v WITH(NOLOCK) ON v.ID_Vendedor = ft.ID_Vendedor
        LEFT JOIN Contactos c WITH(NOLOCK) ON c.ID_Contacto = v.ID_Contacto
        LEFT JOIN Clientes cl WITH(NOLOCK) ON cl.id_cliente = ft.id_cliente
        LEFT JOIN Contactos co WITH(NOLOCK) ON co.id_contacto = cl.id_contacto

        LEFT JOIN Suplidores su WITH(NOLOCK) ON su.id_suplidor = e.ID_Suplidor
        LEFT JOIN Contactos cs WITH(NOLOCK) ON cs.id_contacto = su.id_contacto
        LEFT JOIN tipos_pagos_cata tpc WITH(NOLOCK) ON tpc.id_tipo_pagos = ft.id_tipo_pagos
        WHERE e.disponible = 'N'
          AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
          AND ((@Imei = '') OR (e.Imei = @Imei))
          -- LIKE solo cuando el parametro tiene valor (con RECOMPILE el filtro vacio desaparece del plan)
          AND ((@Suplidor = '') OR (cs.Nombres + ' ' + ISNULL(cs.Apellidos, '') LIKE '%' + @Suplidor + '%'))
          AND ((@Vendedor = '') OR (c.Nombres + ' ' + ISNULL(c.Apellidos, '') LIKE '%' + @Vendedor + '%'))
          AND ((@ID_Modelo = 0) OR (M.ID_Modelo = @ID_Modelo))
          -- Telefono del cliente (EXISTS: un cliente con varios telefonos no duplica la venta)
          AND ((@Telefono = 0) OR EXISTS (SELECT 1 FROM Telefonos te WITH(NOLOCK)
                                           WHERE te.ID_Contacto = co.ID_Contacto AND te.Numero_Telefono = @Telefono))
          -- Buscando por IMEI se ignoran las fechas (se encuentra sin importar cuando se vendio)
          -- Tarea 1.2: rango sin CAST sobre la columna (mismo rango de dias que antes)
          AND (@Imei <> '' OR (
                ((@Fecha_factura_Inicial = '' OR @Fecha_factura_Final = '') OR (df.fecha_registro >= @FFacIni AND df.fecha_registro < @FFacFin))
            AND ((@Fecha_Inicio = '' OR @Fecha_Final = '') OR (e.Fecha_registro >= @FRegIni AND e.Fecha_registro < @FRegFin))
          ))
    )
    INSERT INTO #Resultado
    SELECT * FROM DatosNumerados
    OPTION (RECOMPILE);

    -- Calcular totales de manera eficiente
    DECLARE @TotalRegistros INT = (SELECT COUNT(*) FROM #Resultado);
    DECLARE @TotalInventario MONEY = (SELECT ISNULL(SUM([Costo]), 0) FROM #Resultado);
    DECLARE @TotalFacturado MONEY = (SELECT ISNULL(SUM([Precio Vendido]), 0) FROM #Resultado);
    DECLARE @TotalGanancia MONEY = (@TotalFacturado - @TotalInventario);
    DECLARE @TotalComisionDetalle MONEY = (SELECT ISNULL(SUM([Comision Detalle]), 0) FROM #Resultado);
    DECLARE @TotalComisionXMayor MONEY = (SELECT ISNULL(SUM([Comision Por Mayor]), 0) FROM #Resultado);
    DECLARE @TotalItbis MONEY = (SELECT ISNULL(SUM(Itbis), 0) FROM #Resultado);

    -- Rendimiento: configuracion solo para las filas de la pagina y solo si el modelo es del grupo Laptops (resto NULL)
    UPDATE R
       SET Configuracion = dbo.fn_Equipo_Configuracion_Texto(E.Imei)
      FROM #Resultado R
      INNER JOIN Equipos E ON E.ID_Equipo = R.ID_Equipo
      INNER JOIN Modelos M ON M.ID_Modelo = E.ID_Modelo
     WHERE R.RowNum > (@PageSize * (@PageIndex - 1))
       AND R.RowNum <= (@PageSize * @PageIndex)
       AND M.ID_Grupo = @ID_Grupo_Laptops;

    -- Retornar datos paginados
    SELECT
        *,
        TotalInventario = @TotalInventario,
        TotalFacturado = @TotalFacturado,
        TotalGanancia = @TotalGanancia,
        TotalComisionDetalle = @TotalComisionDetalle,
        TotalComisionXMayor = @TotalComisionXMayor,
        TotalItbis = @TotalItbis,
        Linea = (@PageSize * (@PageIndex - 1) + 1),
        Ultima_Linea = CASE WHEN (@PageSize * @PageIndex) > @TotalRegistros THEN @TotalRegistros ELSE (@PageSize * @PageIndex) END,
        Cantidad_Registros = @TotalRegistros
    FROM #Resultado
    WHERE RowNum > (@PageSize * (@PageIndex - 1))
      AND RowNum <= (@PageSize * @PageIndex)
    ORDER BY RowNum;

    DROP TABLE #Resultado;
END
GO

-- ============================================================
-- SECCION 3: dbo.Ver_Utilidades_Abonos_Credito_Detalle (Tarea 1.1)
-- Parte de la version vigente de SCRIPT_VENDEDOR_ABONO_INICIAL_COMPLETO.sql (rama utilidades-vendedor).
-- Mismo resultado; Historio_Pagos y Detalle_Facturas se leen una vez a tablas temporales en vez de una vez por fila;
-- indices en la Fase 2.
-- ============================================================
CREATE OR ALTER PROCEDURE dbo.Ver_Utilidades_Abonos_Credito_Detalle
    @Sucursal INT = NULL,
    @Fecha_Inicio DATETIME,
    @Fecha_Final DATETIME,
    @Vendedor INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Abonos del periodo con su factura (mismos filtros que la version vigente; NO filtra hp.Estado).
    --    Sin literal en la union: si un numero existe en varias literales la fila se duplica igual que hoy.
    SELECT
        hp.Id, hp.id_Cliente_Suplidor, hp.Fecha_registro, hp.Total_Abono,
        hp.Monto_Retencion_Tarjeta, hp.Pendiente, hp.Usuario, hp.Nota,
        ft.Numero_Factura, ft.literal AS Literal, ft.ID_Sucursal, ft.ID_Cliente, ft.Total, ft.Itbis
    INTO #Abonos
    FROM dbo.Historio_Pagos hp
    INNER JOIN dbo.Facturas ft
        ON ft.Numero_Factura = hp.Numero_factura
       AND ft.ID_Sucursal = hp.Id_Sucursal
       AND ft.ID_Cliente = hp.id_Cliente_Suplidor
    WHERE ft.Estado = 'A'
      AND ft.ID_Tipo_Pagos = 2
      AND ft.ID_Tipo_Factura <> 3
      AND (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
      AND hp.Id_Sucursal = COALESCE(@Sucursal, hp.Id_Sucursal)
      AND hp.Total_Abono > 0
      AND hp.Fecha_registro >= CONVERT(DATE, @Fecha_Inicio)
      AND hp.Fecha_registro < DATEADD(DAY, 1, CONVERT(DATE, @Fecha_Final))
    OPTION (RECOMPILE);

    -- 2. Pagos ACTIVOS de las facturas involucradas (una sola lectura de Historio_Pagos)
    SELECT hp.Id, hp.Numero_factura, hp.Id_Sucursal, hp.id_Cliente_Suplidor,
           hp.Fecha_registro, hp.Pendiente, hp.Monto_Retencion_Tarjeta
    INTO #Pagos
    FROM dbo.Historio_Pagos hp
    WHERE hp.Estado = 'A'
      AND EXISTS (SELECT 1 FROM #Abonos a
                  WHERE a.Numero_Factura = hp.Numero_factura
                    AND a.ID_Sucursal = hp.Id_Sucursal
                    AND a.ID_Cliente = hp.id_Cliente_Suplidor);
    CREATE CLUSTERED INDEX IX_Pagos ON #Pagos (Numero_factura, Id_Sucursal, id_Cliente_Suplidor, Id);

    -- 3. Detalle ACTIVO de las facturas involucradas (una sola lectura de Detalle_Facturas)
    SELECT df.Numero_Factura, df.LiteralF, df.Costo_Equipo
    INTO #Detalle
    FROM dbo.Detalle_Facturas df
    WHERE df.Estado = 'A'
      AND EXISTS (SELECT 1 FROM #Abonos a
                  WHERE a.Numero_Factura = df.Numero_Factura
                    AND df.LiteralF = a.Literal + CONVERT(VARCHAR(10), a.Numero_Factura));
    CREATE CLUSTERED INDEX IX_Detalle ON #Detalle (Numero_Factura, LiteralF);

    -- 4. Resultado: mismas expresiones y mismo orden que la version vigente
    SELECT
        a.Id,
        a.id_Cliente_Suplidor AS IdCliente,
        COALESCE(
            NULLIF(LTRIM(RTRIM(CONCAT(COALESCE(co.Nombres, ''), ' ', COALESCE(co.Apellidos, '')))), ''),
            CONCAT('Cliente #', a.id_Cliente_Suplidor)
        ) AS Cliente,
        a.Numero_Factura AS NumeroFactura,
        a.Fecha_registro AS FechaAbono,
        TRY_CONVERT(DECIMAL(18, 2), a.Total_Abono) AS MontoAbono,
        CONVERT(DECIMAL(18, 2), a.Monto_Retencion_Tarjeta) AS RetencionAbono,
        -- Abono que salda: retencion de todos los abonos activos de la factura hasta este (no es ganancia)
        CONVERT(DECIMAL(18, 2), CASE WHEN a.Pendiente <= 0 THEN retFactura.Retencion ELSE 0 END) AS RetencionFactura,
        CASE WHEN COALESCE(saldoActual.Pendiente, a.Pendiente, 0) <= 0 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS FacturaSaldada,
        CASE WHEN a.Pendiente <= 0 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS EsAbonoQueSaldaFactura,
        costo.CostoFactura,
        CONVERT(DECIMAL(18, 2), a.Total) AS TotalFactura,
        CONVERT(DECIMAL(18, 2), CASE
            WHEN a.Pendiente <= 0 THEN a.Total - a.Itbis - costo.CostoFactura
            ELSE 0
        END) AS GananciaAbono,
        a.Usuario,
        a.Nota
    FROM #Abonos a
    LEFT JOIN dbo.Clientes cl ON cl.ID_Cliente = a.ID_Cliente
    LEFT JOIN dbo.Contactos co ON co.ID_Contacto = cl.ID_Contacto
    OUTER APPLY (
        SELECT COALESCE(SUM(COALESCE(d.Costo_Equipo, 0)), 0) AS CostoFactura
        FROM #Detalle d
        WHERE d.Numero_Factura = a.Numero_Factura
          AND d.LiteralF = a.Literal + CONVERT(VARCHAR(10), a.Numero_Factura)
    ) costo
    OUTER APPLY (
        SELECT TOP (1) p.Pendiente
        FROM #Pagos p
        WHERE p.Numero_factura = a.Numero_Factura
          AND p.Id_Sucursal = a.ID_Sucursal
          AND p.id_Cliente_Suplidor = a.ID_Cliente
        ORDER BY p.Fecha_registro DESC, p.Id DESC
    ) saldoActual
    OUTER APPLY (
        SELECT COALESCE(SUM(COALESCE(p.Monto_Retencion_Tarjeta, 0)), 0) AS Retencion
        FROM #Pagos p
        WHERE p.Numero_factura = a.Numero_Factura
          AND p.Id_Sucursal = a.ID_Sucursal
          AND p.id_Cliente_Suplidor = a.ID_Cliente
          AND p.Id <= a.Id
    ) retFactura
    ORDER BY a.Fecha_registro DESC, a.Id DESC;
END;
GO

-- ============================================================
-- SECCION 4: dbo.Ver_Utilidades_Precio_Detalle (Tarea 1.3)
-- Parte de la version vigente de SCRIPT_VENDEDOR_ABONO_INICIAL_COMPLETO.sql (rama utilidades-vendedor).
-- Mismo resultado (18 columnas, mismos tipos, nombres y orden); Facturas y Detalle_Facturas se leen una vez a
-- tablas temporales en vez de una vez por bloque. El indice por Facturas.Fecha_registro va en la Fase 2.
-- ============================================================
-- Comprobacion previa: si faltan las columnas, no se crea el SP (SET NOEXEC ON hasta el GO del SP).
IF COL_LENGTH('dbo.Reparaciones', 'Costo') IS NULL
   OR COL_LENGTH('dbo.Detalle_Facturas', 'Costo_Equipo') IS NULL
BEGIN
    RAISERROR('Ver_Utilidades_Precio_Detalle NO se creo: falta la columna Reparaciones.Costo o Detalle_Facturas.Costo_Equipo en esta base. Revisar el esquema.', 16, 1);
    SET NOEXEC ON;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[Ver_Utilidades_Precio_Detalle]
@Sucursal int = null,
@Fecha_Inicio datetime,
@Fecha_Final datetime,
@Vendedor int = null
as
begin
Set DateFormat MDY
    SET NOCOUNT ON;

    -- 1. Facturas del periodo con los filtros comunes (una sola lectura de Facturas)
    select f.Numero_Factura, f.Literal, f.ID_Tipo_Factura, f.Monto_Retencion_Tarjeta,
           f.Literal + convert(varchar(10), f.Numero_Factura) as LiteralF
      into #F
      from dbo.Facturas f
     where f.Estado = 'A'
       and f.ID_Tipo_Pagos <> 2
       and f.ID_Tipo_Factura <> 3
       and f.ID_Sucursal = coalesce(@Sucursal, f.ID_Sucursal)
       and (@Vendedor IS NULL OR f.ID_Vendedor = @Vendedor)
       and f.Fecha_registro >= convert(date, @Fecha_Inicio) and f.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
    option (recompile);

    -- 2. Detalle activo de esas facturas (una sola lectura de Detalle_Facturas).
    --    ID_Equipo_Num: solo accesorios y desbloqueos (ID numerico); un serial con letras no rompe la conversion.
    select df.Numero_Factura, df.ID_Equipo, df.ID_Tipo, df.cantidad, df.Total, df.Itbis, df.Costo_Equipo,
           f.ID_Tipo_Factura,
           case when df.ID_Tipo in (2, 5) then try_convert(bigint, df.ID_Equipo) end as ID_Equipo_Num
      into #D
      from dbo.Detalle_Facturas df
     inner join #F f on df.Numero_Factura = f.Numero_Factura
                    and df.literalF = f.LiteralF
     where df.Estado = 'A'
       and df.ID_Tipo in (1, 2, 3, 4, 5);

    -- 3. Resultado: una fila, mismas columnas y mismo orden que la version vigente
	select * from
(
    --Ganancia en Equipo
    select
        coalesce(sum(coalesce(d.costo_equipo, 0)), 0) as Costo_Equipos,
        coalesce(sum(d.total), 0) as Venta_Equipos,
        coalesce(sum(coalesce(d.Itbis, 0)), 0) as Itbis_Equipos,
        coalesce(sum(d.total - coalesce(d.costo_equipo, 0) - coalesce(d.Itbis, 0)), 0) as Ganancia_Equipos
    from #D d
    where d.ID_Tipo = 1
) as EQUIPOS
	, (
		--Ganancia en Accesorio
		select coalesce(sum(coalesce(ac.costo_equipo, 0) * d.cantidad), 0)                                         as Costo_Accesorios
			 , coalesce(sum(d.total), 0)                                                                            as Venta_Accesorios
			 , coalesce(sum(coalesce(d.Itbis, 0)), 0)                                                               as Itbis_Accesorios
			 , coalesce(sum(d.total - (coalesce(ac.costo_equipo, 0) * d.cantidad) - coalesce(d.Itbis, 0)), 0)     as Ganancia_Accesorios
		  from #D d
		 inner join Accesorios ac on ac.id_accesorio = d.ID_Equipo_Num
		 where d.ID_Tipo = 2) as ACCESORIOS
	, (
		--Ganancia en reparaciones (una reparacion por linea: por ID_Reparacion o por Imei)
		select coalesce(sum(coalesce(rp.Costo, 0) * coalesce(d.cantidad, 1)), 0)                                              as Costo_Reparaciones
			 , coalesce(sum(d.Total), 0)                                                                                      as Venta_Reparaciones
			 , coalesce(sum(coalesce(d.Itbis, 0)), 0)                                                                         as Itbis_Reparaciones
			 , coalesce(sum(d.Total - coalesce(rp.Costo, 0) * coalesce(d.cantidad, 1) - coalesce(d.Itbis, 0)), 0)           as Ganancia_Reparaciones
		  from #D d
		 cross apply (select top (1) r.Costo
		                from dbo.Reparaciones r
		               where r.Numero_Factura = d.Numero_Factura
		                 and r.Estado = 'A'
		                 and (d.ID_Equipo = convert(varchar(30), r.ID_Reparacion) or d.ID_Equipo = convert(varchar(30), r.Imei))
		               order by case when d.ID_Equipo = convert(varchar(30), r.ID_Reparacion) then 0 else 1 end, r.ID_Reparacion) rp
		 where d.ID_Tipo in (3, 4)
		   and d.ID_Tipo_Factura = 4) as REPARACIONES
	, (
		--Ganancia en desbloqueo (logica sin cambios; pendiente de revisar)
		select coalesce(sum(dd.SubTotal * d.cantidad), 0)                       as Costo_Desbloqueos
			 , coalesce(sum(d.total), 0)                                         as Venta_Desbloqueos
			 , coalesce(sum(d.Itbis), 0)                                         as Itbis_Desbloqueos
			 , coalesce(sum(d.total - (dd.SubTotal * d.cantidad) - d.Itbis), 0)  as Ganancia_Desbloqueos
		  from #D d
		 inner join dbo.Desbloqueos dd on dd.ID_Desbloqueos = d.ID_Equipo_Num
		                              and dd.numero_factura = d.Numero_Factura
		                              and dd.Estado = 'A'
		 where d.ID_Tipo = 5) as DESBLOQUEOS
	, (
		-- Abonos recibidos durante el período en facturas a crédito.
		-- Se presentan por separado; no se suman las ventas completas ni se atribuyen a una categoría.
		-- Con vendedor: cuentan para el vendedor de la factura.
		select coalesce(sum(try_convert(decimal(18, 2), hp.Total_Abono)), 0) as Abonos_Credito
		  from dbo.Historio_Pagos hp
		 inner join dbo.Facturas ft
		    on ft.Numero_Factura = hp.Numero_factura
		   and ft.ID_Sucursal = hp.Id_Sucursal
		   and ft.ID_Cliente = hp.id_Cliente_Suplidor
		 where ft.Estado = 'A'
		   and ft.ID_Tipo_Pagos = 2
		   and ft.ID_Tipo_Factura <> 3
		   and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		   and hp.Id_Sucursal = coalesce(@Sucursal, hp.Id_Sucursal)
		   and hp.Total_Abono > 0
		   and hp.Fecha_registro >= convert(date, @Fecha_Inicio) and hp.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
	) as ABONOS_CREDITO
	, (
		-- Retencion de tarjeta de las facturas de venta del periodo (a nivel de factura, sin prorrateo)
		select coalesce(sum(f.Monto_Retencion_Tarjeta), 0) as Retencion_Tarjeta
		  from #F f
	) as RETENCION
end
GO

-- Restaura la ejecucion normal (si la comprobacion previa la desactivo, lo siguiente corre igual).
SET NOEXEC OFF;
GO

-- ============================================================
-- SECCION 5: SP del Dashboard (Tarea 3 de la Fase 3): los widgets reciben solo lo que muestran.
-- Antes el front pedia TODOS los equipos (pageSize = 999999) y agrupaba en el navegador.
-- Mismas filas de origen (mismas uniones y filtros que Proc_Equipo_Consulta_Vendidos / Proc_Equipo_Disponible_Consulta
-- con los parametros que usa el Dashboard) y la misma regla de calculo que el front:
--   * Grupo = Descripcion del modelo EXACTA (distingue mayusculas y espacios, como el Map del navegador); vacia = 'Sin modelo'.
--   * Fechas al segundo (la API las manda como texto sin milisegundos).
--   * Empates: el orden de aparicion que tenia la lista del navegador.
-- El ranking, el margen, la velocidad y la categoria los sigue calculando el front con estos totales.
--   5.1 Proc_Dashboard_Top_Modelos            (widget "Top modelos mas vendidos": top N agrupado)
--   5.2 Proc_Dashboard_Top_Modelos_Detalle    (equipos de un modelo, solo al abrir el detalle)
--   5.3 Proc_Dashboard_Equipos_Lentos         (widget "Equipos con mas tiempo en inventario": top N agrupado)
--   5.4 Proc_Dashboard_Equipos_Lentos_Detalle (equipos de un modelo, solo al abrir el detalle)
-- ============================================================
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
CREATE OR ALTER PROCEDURE dbo.Proc_Dashboard_Top_Modelos
    @Fecha_factura_Inicial DATETIME = '',
    @Fecha_factura_Final DATETIME = '',
    @Almacen INT = 4,
    @Limite INT = 5
AS
BEGIN
    SET NOCOUNT ON;

    -- Igual que Proc_Equipo_Consulta_Vendidos
    IF @Almacen = 4 SET @Almacen = 0;
    IF @Almacen > 0 SET @Almacen = ISNULL((SELECT TOP 1 Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen), 0);
    DECLARE @FFacIni DATETIME = CAST(@Fecha_factura_Inicial AS DATE),
            @FFacFin DATETIME = DATEADD(DAY, 1, CAST(@Fecha_factura_Final AS DATE));

    ;WITH V AS (
        SELECT
            ROW_NUMBER() OVER (ORDER BY ft.fecha_registro DESC, e.Imei ASC) AS RowNum,
            CASE WHEN DATALENGTH(ISNULL(M.Descripcion, '')) = 0 THEN 'Sin modelo' ELSE M.Descripcion END AS Modelo,
            CAST(df.total AS DECIMAL(18, 2)) AS Venta,
            CAST(E.Costo_Equipo AS DECIMAL(18, 2)) AS Costo,
            -- Dias de rotacion: (fecha facturado - fecha registro) en dias completos, minimo 0; sin alguna fecha no cuenta
            CASE WHEN E.Fecha_registro IS NULL OR df.fecha_registro IS NULL THEN NULL
                 ELSE CASE WHEN S.Segundos < 0 THEN 0 ELSE S.Segundos / 86400 END
            END AS Dias
        FROM Equipos e WITH(NOLOCK)
        INNER JOIN Modelos M WITH(NOLOCK) ON e.ID_Modelo = M.ID_Modelo
        INNER JOIN Detalle_Facturas df WITH(NOLOCK) ON e.Imei = df.ID_Equipo AND df.estado = 'A' AND df.ID_Tipo = 1
        INNER JOIN Facturas ft WITH(NOLOCK) ON ft.Numero_Factura = df.Numero_Factura
                                            AND ft.Literal = LEFT(df.LiteralF, 1)
                                            AND SUBSTRING(df.LiteralF, 2, 10) = CONVERT(VARCHAR(10), df.Numero_Factura)
                                            AND ft.estado = 'A' AND ft.ID_Tipo_Factura <> 3
        INNER JOIN Almacen_Cata al WITH(NOLOCK) ON E.ID_Almacen = al.ID_Almacen
        CROSS APPLY (SELECT DATEDIFF_BIG(SECOND,
                        DATEADD(MILLISECOND, -DATEPART(MILLISECOND, E.Fecha_registro), E.Fecha_registro),
                        DATEADD(MILLISECOND, -DATEPART(MILLISECOND, df.fecha_registro), df.fecha_registro)) AS Segundos) S
        WHERE e.disponible = 'N'
          AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
          AND ((@Fecha_factura_Inicial = '' OR @Fecha_factura_Final = '') OR (df.fecha_registro >= @FFacIni AND df.fecha_registro < @FFacFin))
    )
    SELECT TOP (@Limite)
        MIN(Modelo) AS Modelo,
        COUNT(*) AS CantidadVendida,
        ISNULL(SUM(Venta), 0) AS TotalVentas,
        ISNULL(SUM(Costo), 0) AS TotalCostos,
        ISNULL(AVG(CAST(Dias AS FLOAT)), 0) AS DiasPromedioRotacion
    FROM V
    GROUP BY Modelo COLLATE Latin1_General_BIN2, DATALENGTH(Modelo)
    ORDER BY COUNT(*) DESC, MIN(RowNum)
    OPTION (RECOMPILE);
END
GO

CREATE OR ALTER PROCEDURE dbo.Proc_Dashboard_Top_Modelos_Detalle
    @Modelo VARCHAR(300),
    @Fecha_factura_Inicial DATETIME = '',
    @Fecha_factura_Final DATETIME = '',
    @Almacen INT = 4
AS
BEGIN
    SET NOCOUNT ON;

    IF @Almacen = 4 SET @Almacen = 0;
    IF @Almacen > 0 SET @Almacen = ISNULL((SELECT TOP 1 Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen), 0);
    DECLARE @FFacIni DATETIME = CAST(@Fecha_factura_Inicial AS DATE),
            @FFacFin DATETIME = DATEADD(DAY, 1, CAST(@Fecha_factura_Final AS DATE));

    -- Mismo criterio que el front: descripcion sin espacios a los lados y sin distinguir mayusculas
    SELECT
        e.Imei,
        ISNULL(NULLIF(LTRIM(RTRIM(co.Nombres + ' ' + ISNULL(co.Apellidos, ''))), ''), 'Cliente no encontrado') AS Cliente,
        CAST(df.total AS DECIMAL(18, 2)) AS [Precio Vendido],
        df.fecha_registro AS [Fecha facturado],
        E.Fecha_registro
    FROM Equipos e WITH(NOLOCK)
    INNER JOIN Modelos M WITH(NOLOCK) ON e.ID_Modelo = M.ID_Modelo
    INNER JOIN Detalle_Facturas df WITH(NOLOCK) ON e.Imei = df.ID_Equipo AND df.estado = 'A' AND df.ID_Tipo = 1
    INNER JOIN Facturas ft WITH(NOLOCK) ON ft.Numero_Factura = df.Numero_Factura
                                        AND ft.Literal = LEFT(df.LiteralF, 1)
                                        AND SUBSTRING(df.LiteralF, 2, 10) = CONVERT(VARCHAR(10), df.Numero_Factura)
                                        AND ft.estado = 'A' AND ft.ID_Tipo_Factura <> 3
    INNER JOIN Almacen_Cata al WITH(NOLOCK) ON E.ID_Almacen = al.ID_Almacen
    LEFT JOIN Clientes cl WITH(NOLOCK) ON cl.id_cliente = ft.id_cliente
    LEFT JOIN Contactos co WITH(NOLOCK) ON co.id_contacto = cl.id_contacto
    WHERE e.disponible = 'N'
      AND LTRIM(RTRIM(ISNULL(M.Descripcion, ''))) = LTRIM(RTRIM(@Modelo))
      AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
      AND ((@Fecha_factura_Inicial = '' OR @Fecha_factura_Final = '') OR (df.fecha_registro >= @FFacIni AND df.fecha_registro < @FFacFin))
    ORDER BY ft.fecha_registro DESC, e.Imei ASC
    OPTION (RECOMPILE);
END
GO

CREATE OR ALTER PROCEDURE dbo.Proc_Dashboard_Equipos_Lentos
    @Ahora DATETIME,          -- fecha y hora local del navegador (los dias se cuentan hasta ese momento, como hoy)
    @Almacen INT = 4,
    @Limite INT = 5
AS
BEGIN
    SET NOCOUNT ON;

    -- Igual que Proc_Equipo_Disponible_Consulta
    IF @Almacen = 4
        SET @Almacen = 0;
    ELSE
        SET @Almacen = (SELECT Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen);

    ;WITH R AS (
        SELECT
            E.ID_Equipo,
            CASE WHEN DATALENGTH(ISNULL(M.Descripcion, '')) = 0 THEN 'Sin modelo' ELSE M.Descripcion END AS Modelo,
            E.Costo_Equipo AS Costo,
            AC.Descripcion_Almacen,
            -- Dias en inventario: (ahora - fecha registro) en dias completos; sin fecha cuenta 0
            CASE WHEN E.Fecha_registro IS NULL THEN 0
                 ELSE FLOOR(DATEDIFF_BIG(SECOND,
                        DATEADD(MILLISECOND, -DATEPART(MILLISECOND, E.Fecha_registro), E.Fecha_registro),
                        @Ahora) / 86400.0)
            END AS Dias
        FROM Equipos AS E WITH(NOLOCK)
            JOIN Modelos AS M ON E.ID_Modelo = M.ID_Modelo
            JOIN dbo.Tecnologias_Cata AS T ON E.ID_Tecnologia = T.ID_Tecnologia
            JOIN dbo.Garantias_Cata AS G ON E.ID_Garantia = G.ID_Garantia
            JOIN dbo.Estados_Bloqueos_Cata AS Es ON E.ID_Estado_Bloqueo = Es.ID_Estado_Bloqueo
            LEFT JOIN dbo.Suplidores AS S ON E.ID_Suplidor = S.ID_Suplidor
            JOIN dbo.Almacen_Cata AS AC ON E.ID_Almacen = AC.ID_Almacen
            JOIN Contactos C ON S.ID_Contacto = C.ID_Contacto
        WHERE (C.Nombres = '' OR C.Nombres + ' ' + C.Apellidos LIKE '%%')
          AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
          AND E.Disponible = 'S'
    ), G AS (
        SELECT R.*,
               FIRST_VALUE(R.Descripcion_Almacen) OVER (PARTITION BY R.Modelo COLLATE Latin1_General_BIN2, DATALENGTH(R.Modelo)
                                                        ORDER BY R.ID_Equipo ROWS UNBOUNDED PRECEDING) AS PrimerAlmacen
        FROM R
    )
    SELECT TOP (@Limite)
        MIN(Modelo) AS Modelo,
        CAST(FLOOR(CAST(SUM(Dias) AS DECIMAL(38, 10)) / COUNT(*) + 0.5) AS INT) AS DiasPromedio,  -- Math.round del front
        COUNT(*) AS CantidadEquipos,
        ISNULL(SUM(Costo), 0) AS CostoTotal,
        MIN(PrimerAlmacen) AS Almacen
    FROM G
    GROUP BY Modelo COLLATE Latin1_General_BIN2, DATALENGTH(Modelo)
    ORDER BY DiasPromedio DESC, MIN(ID_Equipo)
    OPTION (RECOMPILE);
END
GO

CREATE OR ALTER PROCEDURE dbo.Proc_Dashboard_Equipos_Lentos_Detalle
    @Modelo VARCHAR(300),
    @Almacen INT = 4
AS
BEGIN
    SET NOCOUNT ON;

    IF @Almacen = 4
        SET @Almacen = 0;
    ELSE
        SET @Almacen = (SELECT Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen);

    -- Mismo grupo exacto que el resumen (el front guardaba los equipos de cada grupo)
    SELECT
        E.ID_Equipo AS numero,
        E.Imei,
        M.Descripcion,
        C.Nombres + ' ' + C.Apellidos AS Suplidor,
        AC.Descripcion_Almacen,
        E.Costo_Equipo AS [Costo],
        E.Fecha_registro
    FROM Equipos AS E WITH(NOLOCK)
        JOIN Modelos AS M ON E.ID_Modelo = M.ID_Modelo
        JOIN dbo.Tecnologias_Cata AS T ON E.ID_Tecnologia = T.ID_Tecnologia
        JOIN dbo.Garantias_Cata AS G ON E.ID_Garantia = G.ID_Garantia
        JOIN dbo.Estados_Bloqueos_Cata AS Es ON E.ID_Estado_Bloqueo = Es.ID_Estado_Bloqueo
        LEFT JOIN dbo.Suplidores AS S ON E.ID_Suplidor = S.ID_Suplidor
        JOIN dbo.Almacen_Cata AS AC ON E.ID_Almacen = AC.ID_Almacen
        JOIN Contactos C ON S.ID_Contacto = C.ID_Contacto
        CROSS APPLY (SELECT CASE WHEN DATALENGTH(ISNULL(M.Descripcion, '')) = 0 THEN 'Sin modelo' ELSE M.Descripcion END AS Clave) K
    WHERE (C.Nombres = '' OR C.Nombres + ' ' + C.Apellidos LIKE '%%')
      AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
      AND E.Disponible = 'S'
      AND K.Clave COLLATE Latin1_General_BIN2 = @Modelo COLLATE Latin1_General_BIN2
      AND DATALENGTH(K.Clave) = DATALENGTH(@Modelo)
    ORDER BY E.ID_Equipo
    OPTION (RECOMPILE);
END
GO


-- ============================================================
-- SECCION 6: Indices de apoyo (Fase 2)
-- Antes estaban en SCRIPT_RENDIMIENTO_INDICES.sql (ya no existe; todo va en este archivo).
-- Idempotente: cada indice se crea solo si no existe uno con ese nombre en esa tabla; si a la tabla le falta
-- una columna (esquema distinto en alguna empresa), ese indice se salta y se avisa en Mensajes.
-- ONLINE: se intenta ONLINE = ON; si la edicion no lo admite se repite con ONLINE = OFF (la tabla queda bloqueada
-- unos segundos mientras se crea). Por eso, en una base donde los indices todavia no existen, correr de noche.
--   IX_Detalle_Facturas_Factura   Detalle_Facturas (Numero_Factura, LiteralF)
--   IX_Detalle_Facturas_Equipo    Detalle_Facturas (ID_Equipo)
--   IX_Historio_Pagos_Factura     Historio_Pagos (Numero_factura, Id_Sucursal, id_Cliente_Suplidor)
--   IX_Historio_Pagos_Fecha       Historio_Pagos (Fecha_registro)
--   IX_Facturas_Fecha             Facturas (Fecha_Registro)
--   IX_Equipos_Disponible_Almacen Equipos (Disponible, ID_Almacen)
-- ============================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

DECLARE @Indices TABLE (
    Orden   INT PRIMARY KEY,
    Tabla   SYSNAME,
    Nombre  SYSNAME,
    Clave   NVARCHAR(400),
    Incluye NVARCHAR(800)
);

INSERT @Indices (Orden, Tabla, Nombre, Clave, Incluye) VALUES
-- 1) Detalle por factura: #D de Ver_Utilidades_Precio_Detalle, #Detalle de Ver_Utilidades_Abonos_Credito_Detalle
(1, 'Detalle_Facturas', 'IX_Detalle_Facturas_Factura',
    'Numero_Factura, LiteralF',
    'Estado, ID_Tipo, ID_Equipo, cantidad, Total, Itbis, Costo_Equipo'),
-- 2) Detalle por equipo: union Equipos.Imei = Detalle_Facturas.ID_Equipo de Proc_Equipo_Consulta_Vendidos.
--    Total, Itbis y Fecha_registro agregados (los lee Vendidos: Precio Vendido, Itbis, Fecha facturado y filtro de fecha).
(2, 'Detalle_Facturas', 'IX_Detalle_Facturas_Equipo',
    'ID_Equipo',
    'Numero_Factura, LiteralF, Estado, ID_Tipo, Total, Itbis, Fecha_registro'),
-- 3) Pagos por factura: #Pagos de Ver_Utilidades_Abonos_Credito_Detalle (saldo actual y retencion acumulada)
(3, 'Historio_Pagos', 'IX_Historio_Pagos_Factura',
    'Numero_factura, Id_Sucursal, id_Cliente_Suplidor',
    'Estado, Id, Fecha_registro, Pendiente, Monto_Retencion_Tarjeta, Total_Abono'),
-- 4) Pagos por fecha: #Abonos de Ver_Utilidades_Abonos_Credito_Detalle y bloque ABONOS_CREDITO de Ver_Utilidades_Precio_Detalle
(4, 'Historio_Pagos', 'IX_Historio_Pagos_Fecha',
    'Fecha_registro',
    'Id_Sucursal, Numero_factura, id_Cliente_Suplidor, Total_Abono, Estado'),
-- 5) Facturas por fecha: #F de Ver_Utilidades_Precio_Detalle y rango de fechas de Proc_Facturas_Consulta.
--    Numero_Factura y Literal (clave de la PK clustered) ya van incluidas solas.
(5, 'Facturas', 'IX_Facturas_Fecha',
    'Fecha_Registro',
    'Estado, ID_Tipo_Pagos, ID_Tipo_Factura, ID_Sucursal, ID_Vendedor, ID_Cliente, Total, Itbis, Monto_Retencion_Tarjeta'),
-- 6) Equipos disponibles: SUM(Costo_Equipo) de Proc_Equipo_Disponible_Consulta (cubierto completo) y #Temporal.
--    Imei (clave de la PK clustered) ya va incluida sola.
(6, 'Equipos', 'IX_Equipos_Disponible_Almacen',
    'Disponible, ID_Almacen',
    'ID_Modelo, ID_Suplidor, Costo_Equipo, Precio_Detalle, Precio_Por_Mayor, Fecha_registro');

DECLARE @i INT = 1, @Max INT = (SELECT MAX(Orden) FROM @Indices);
DECLARE @Tabla SYSNAME, @Nombre SYSNAME, @Clave NVARCHAR(400), @Incluye NVARCHAR(800);
DECLARE @Faltan NVARCHAR(400), @Sql NVARCHAR(MAX);

WHILE @i <= @Max
BEGIN
    SELECT @Tabla = Tabla, @Nombre = Nombre, @Clave = Clave, @Incluye = Incluye
      FROM @Indices WHERE Orden = @i;

    IF OBJECT_ID('dbo.' + @Tabla, 'U') IS NULL
        PRINT 'SALTADO ' + @Nombre + ': no existe la tabla dbo.' + @Tabla + '.';
    ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.' + @Tabla) AND name = @Nombre)
        PRINT 'YA EXISTE ' + @Nombre + ' (sin cambios).';
    ELSE
    BEGIN
        -- Columnas de la definicion que no existen en esta base
        SELECT @Faltan = STRING_AGG(LTRIM(RTRIM(s.value)), ', ')
          FROM STRING_SPLIT(@Clave + ',' + @Incluye, ',') s
         WHERE COL_LENGTH('dbo.' + @Tabla, LTRIM(RTRIM(s.value))) IS NULL;

        IF @Faltan IS NOT NULL
            PRINT 'SALTADO ' + @Nombre + ': faltan columnas en dbo.' + @Tabla + ': ' + @Faltan + '. Revisar el esquema.';
        ELSE
        BEGIN
            SET @Sql = N'CREATE NONCLUSTERED INDEX ' + QUOTENAME(@Nombre) + N' ON dbo.' + QUOTENAME(@Tabla)
                     + N' (' + @Clave + N') INCLUDE (' + @Incluye + N')';
            BEGIN TRY
                EXEC (@Sql + N' WITH (ONLINE = ON);');
                PRINT 'CREADO ' + @Nombre + ' (ONLINE).';
            END TRY
            BEGIN CATCH
                PRINT 'ONLINE no disponible para ' + @Nombre + ' (' + ERROR_MESSAGE() + '). Se crea con ONLINE = OFF.';
                EXEC (@Sql + N' WITH (ONLINE = OFF);');
                PRINT 'CREADO ' + @Nombre + ' (OFFLINE).';
            END CATCH
        END
    END

    SET @Faltan = NULL;
    SET @i += 1;
END
GO

-- ============================================================
-- VERIFICACION (solo lectura): indices creados, columnas y tamano en MB.
-- Quitar el comentario y ejecutar despues del script. Esperado: 6 filas.
-- ============================================================
/*
SELECT  t.name                         AS Tabla,
        i.name                         AS Indice,
        (SELECT STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal)
           FROM sys.index_columns ic
           JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
          WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0)      AS Clave,
        (SELECT STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.index_column_id)
           FROM sys.index_columns ic
           JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
          WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 1) AS Incluye,
        SUM(ps.row_count)                                       AS Filas,
        CAST(SUM(ps.used_page_count) * 8 / 1024.0 AS DECIMAL(10, 2)) AS Tamano_MB
FROM sys.indexes i
JOIN sys.tables t ON t.object_id = i.object_id
JOIN sys.dm_db_partition_stats ps ON ps.object_id = i.object_id AND ps.index_id = i.index_id
WHERE i.name IN ('IX_Detalle_Facturas_Factura', 'IX_Detalle_Facturas_Equipo',
                 'IX_Historio_Pagos_Factura',   'IX_Historio_Pagos_Fecha',
                 'IX_Facturas_Fecha',           'IX_Equipos_Disponible_Almacen')
GROUP BY t.name, i.name, i.object_id, i.index_id
ORDER BY t.name, i.name;
*/

-- VERIFICACION GENERAL (solo lectura): todo lo de este script quedo en la base. Esperado: Faltan = 0 en las dos filas.
/*
SELECT 'SP' AS Tipo, 8 AS Esperados,
       (SELECT COUNT(*) FROM sys.procedures WHERE name IN ('Proc_Equipo_Disponible_Consulta', 'Proc_Equipo_Consulta_Vendidos',
            'Ver_Utilidades_Abonos_Credito_Detalle', 'Ver_Utilidades_Precio_Detalle', 'Proc_Dashboard_Top_Modelos',
            'Proc_Dashboard_Top_Modelos_Detalle', 'Proc_Dashboard_Equipos_Lentos', 'Proc_Dashboard_Equipos_Lentos_Detalle')) AS Encontrados,
       8 - (SELECT COUNT(*) FROM sys.procedures WHERE name IN ('Proc_Equipo_Disponible_Consulta', 'Proc_Equipo_Consulta_Vendidos',
            'Ver_Utilidades_Abonos_Credito_Detalle', 'Ver_Utilidades_Precio_Detalle', 'Proc_Dashboard_Top_Modelos',
            'Proc_Dashboard_Top_Modelos_Detalle', 'Proc_Dashboard_Equipos_Lentos', 'Proc_Dashboard_Equipos_Lentos_Detalle')) AS Faltan
UNION ALL
SELECT 'Indices', 6,
       (SELECT COUNT(*) FROM sys.indexes WHERE name IN ('IX_Detalle_Facturas_Factura', 'IX_Detalle_Facturas_Equipo', 'IX_Historio_Pagos_Factura',
            'IX_Historio_Pagos_Fecha', 'IX_Facturas_Fecha', 'IX_Equipos_Disponible_Almacen')),
       6 - (SELECT COUNT(*) FROM sys.indexes WHERE name IN ('IX_Detalle_Facturas_Factura', 'IX_Detalle_Facturas_Equipo', 'IX_Historio_Pagos_Factura',
            'IX_Historio_Pagos_Fecha', 'IX_Facturas_Fecha', 'IX_Equipos_Disponible_Almacen'));
*/

-- ============================================================
-- SECCION V: VERIFICACIONES DE SOLO LECTURA (COMENTADAS)
-- Para usar ANTES de aplicar las secciones correspondientes, en SSMS, en la base de pruebas (misma conexion/ventana).
-- Quitar el comentario del bloque (borrar la linea que abre y la que cierra el comentario de bloque).
--
-- V.1 (Tarea 1.0, secciones 1 y 2)
--   Ejecutar por lotes (separados por GO) en orden: V1.1, V1.2, V1.3, V1.3b, V1.4.
--   Los procedimientos #Disp_v2 y #Vend_v2 son TEMPORALES (solo existen en esa sesion); no se modifica ningun SP de la base.
--   Los SP actuales se llaman como dbo.Proc_... (version vigente en la base).
--   Si la base es grande, en V1.3 editar @pVend para filtrar fechas (ejemplo en el comentario) y asi no traer todo el historial.
--
-- V.3 (Tarea 1.3, seccion 4): mas abajo, por lotes en orden V3.1, V3.2, V3.3 (ver su encabezado).
-- No incluir en este bloque nada que cierre el comentario de bloque.
-- ============================================================
/*
-- ---------- V1.1 Procedimientos temporales con el cuerpo NUEVO ----------
IF OBJECT_ID('tempdb..#Disp_v2') IS NOT NULL DROP PROCEDURE #Disp_v2;
GO
CREATE PROCEDURE #Disp_v2
    @PageIndex INT,
    @PageSize INT,
    @Almacen INT = 0,
    @Suplidor VARCHAR(60) = '',
    @Imei VARCHAR(60) = '',
    @ID_Modelo INT = 0,
    @Grupo INT = NULL,
    @ID_Marca INT = NULL,
    @Fecha_Inicio DATETIME = '',
    @Fecha_Final DATETIME = ''
AS
BEGIN
    DECLARE @FechaI DATETIME, @FechaF DATETIME
    SET @FechaI = @Fecha_Inicio
    SET @FechaF = @Fecha_Final
    IF @Almacen = 4
        SET @Almacen = 0;
    ELSE
        SET @Almacen = (SELECT Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen);
    DECLARE @FIni INT, @FFin INT
    SET @FIni = YEAR(@FechaI) * 10000 + MONTH(@FechaI) * 100 + DAY(@FechaI)
    SET @FFin = YEAR(@FechaF) * 10000 + MONTH(@FechaF) * 100 + DAY(@FechaF)
    DECLARE @PageIni INT, @PageEnd INT, @Linea INT
    DECLARE @ID_Grupo_Laptops INT = (SELECT TOP 1 ID_Grupo FROM dbo.Grupos_Cata WHERE Descripcion = 'Laptops');
    SET @PageIni = 0;
    SET @PageEnd = 0;
    SET @PageIndex = CASE WHEN @PageIndex = 0 THEN 1 ELSE @PageIndex END;
    SET @PageEnd = (@PageIndex * @PageSize);
    SET @PageIni = (@PageEnd - @PageSize);
    DECLARE @TotalInventario MONEY;
    SELECT @TotalInventario = SUM(Costo_Equipo)
      FROM Equipos E
      INNER JOIN Modelos AS M ON E.ID_Modelo = M.ID_Modelo
      LEFT JOIN dbo.Suplidores AS su ON su.id_suplidor = E.ID_Suplidor
      LEFT JOIN contactos AS CS ON CS.id_contacto = su.id_contacto
      WHERE (CS.Nombres = '' OR CS.Nombres + ' ' + CS.Apellidos LIKE '%' + @Suplidor + '%')
        AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
        AND ((@ID_Modelo = 0) OR (E.ID_Modelo = @ID_Modelo))
        AND (@Grupo IS NULL OR M.ID_Grupo = @Grupo)
        AND (@ID_Marca IS NULL OR M.ID_Marca = @ID_Marca)
        AND ((@Fecha_Inicio = '' AND @Fecha_Final = '') OR (YEAR(E.Fecha_registro) * 10000 + MONTH(E.Fecha_registro) * 100 + DAY(E.Fecha_registro)) BETWEEN @FIni AND @FFin)
        AND E.Disponible = 'S';
    SELECT  E.ID_Equipo numero,
            E.Imei,
            M.Descripcion,
            T.Tecnologia_Descripcion AS Tecnologia,
            G.Descripcion_Garantia AS Garantia,
            Es.Descripcion_Estado_Bloqueo AS [Estado Bloqueo],
            E.Precio_Por_Mayor AS [Por Mayor],
            E.Precio_Detalle AS [Al Detalle],
            E.Costo_Equipo AS [Costo],
            E.Comision_Detalle AS [Comision Detalle],
            E.Comision_Por_Mayor AS [Comision Por Mayor],
            E.Desbloqueado,
            E.Disponible,
            E.Nota_Adicional AS Nota,
            AC.Descripcion_Almacen,
            C.Nombres + ' ' + C.Apellidos AS Suplidor,
            S.ID_Suplidor,
            M.ID_Modelo,
            E.ID_Almacen,
            E.Fecha_registro,
            TotalInventario = @TotalInventario,
            M.ID_Grupo,
            ISNULL(GC.Descripcion, '') AS Grupo
    INTO #Temporal
    FROM Equipos AS E WITH(NOLOCK)
        JOIN Modelos AS M ON E.ID_Modelo = M.ID_Modelo
        JOIN dbo.Tecnologias_Cata AS T ON E.ID_Tecnologia = T.ID_Tecnologia
        JOIN dbo.Garantias_Cata AS G ON E.ID_Garantia = G.ID_Garantia
        JOIN dbo.Estados_Bloqueos_Cata AS Es ON E.ID_Estado_Bloqueo = Es.ID_Estado_Bloqueo
        LEFT JOIN dbo.Suplidores AS S ON E.ID_Suplidor = S.ID_Suplidor
        JOIN dbo.Almacen_Cata AS AC ON E.ID_Almacen = AC.ID_Almacen
        JOIN Contactos C ON S.ID_Contacto = C.ID_Contacto
        LEFT JOIN dbo.Grupos_Cata AS GC ON M.ID_Grupo = GC.ID_Grupo
    WHERE
        (C.Nombres = '' OR C.Nombres + ' ' + C.Apellidos LIKE '%' + @Suplidor + '%')
        AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
        AND ((@Imei = '') OR (E.Imei = @Imei))
        AND ((@ID_Modelo = 0) OR (E.ID_Modelo = @ID_Modelo))
        AND (@Grupo IS NULL OR M.ID_Grupo = @Grupo)
        AND (@ID_Marca IS NULL OR M.ID_Marca = @ID_Marca)
        AND ((@Fecha_Inicio = '' AND @Fecha_Final = '') OR (YEAR(E.Fecha_registro) * 10000 + MONTH(E.Fecha_registro) * 100 + DAY(E.Fecha_registro)) BETWEEN @FIni AND @FFin)
        AND E.Disponible = 'S'
    ORDER BY M.Descripcion
    DECLARE @Registros INT
    SET @Registros = (SELECT COUNT(numero) FROM #Temporal);
    IF @PageEnd > @Registros
        SET @PageEnd = @Registros
    SELECT *,
           Configuracion = CASE WHEN ID_Grupo = @ID_Grupo_Laptops THEN dbo.fn_Equipo_Configuracion_Texto(Imei) END,
           Linea = @PageIni + 1,
           Ultima_Linea = @PageEnd,
           Cantidad_Registros = @Registros
    FROM #Temporal
    ORDER BY numero
    OFFSET @PageSize * (@PageIndex - 1) ROWS
    FETCH NEXT @PageSize ROWS ONLY OPTION (RECOMPILE);
    DROP TABLE #Temporal
END
GO

IF OBJECT_ID('tempdb..#Vend_v2') IS NOT NULL DROP PROCEDURE #Vend_v2;
GO
CREATE PROCEDURE #Vend_v2
@PageIndex int,
@PageSize Int,
@Almacen int = 0,
@Imei varchar(30) = '',
@Telefono bigint = 0,
@Suplidor varchar(150) = '',
@Vendedor varchar(150) = '',
@ID_Modelo int = 0,
@Fecha_factura_Inicial datetime = '',
@Fecha_factura_Final datetime = '',
@Fecha_Inicio datetime = '',
@Fecha_Final datetime = ''
AS
BEGIN
    SET NOCOUNT ON;

    SET @PageIndex = CASE WHEN @PageIndex <= 0 THEN 1 ELSE @PageIndex END;

    -- Convertir almacén si es necesario
    IF @Almacen = 4 SET @Almacen = 0;
    IF @Almacen > 0 SET @Almacen = ISNULL((SELECT TOP 1 Id_almacen FROM Sucursales_cata WHERE ID_Sucursal = @Almacen), 0);

    -- Rendimiento: grupo Laptops leido una sola vez (la configuracion solo aplica a laptops)
    DECLARE @ID_Grupo_Laptops INT = (SELECT TOP 1 ID_Grupo FROM dbo.Grupos_Cata WHERE Descripcion = 'Laptops');

    -- Tarea 1.2: limites de fecha calculados una vez (fin = dia siguiente, exclusivo)
    DECLARE @FFacIni DATETIME = CAST(@Fecha_factura_Inicial AS DATE),
            @FFacFin DATETIME = DATEADD(DAY, 1, CAST(@Fecha_factura_Final AS DATE)),
            @FRegIni DATETIME = CAST(@Fecha_Inicio AS DATE),
            @FRegFin DATETIME = DATEADD(DAY, 1, CAST(@Fecha_Final AS DATE));

    -- Tabla temporal para resultados
    CREATE TABLE #Resultado (
        RowNum INT,
        ID_Equipo INT,
        Imei VARCHAR(50),
        Descripcion VARCHAR(MAX),
        [Por Mayor] DECIMAL(18,2),
        [Al Detalle] DECIMAL(18,2),
        [Costo] DECIMAL(18,2),
        [Precio Vendido] DECIMAL(18,2),
        [Tipo Factura] VARCHAR(100),
        Desb VARCHAR(50),
        Itbis DECIMAL(18,2),
        Nota VARCHAR(MAX),
        Descripcion_Almacen VARCHAR(100),
        Suplidor VARCHAR(MAX),
        Vendedor VARCHAR(MAX),
        cliente VARCHAR(MAX),
        [Fecha facturado] DATETIME,
        Factura VARCHAR(50),
        Fecha_registro DATETIME,
        [Comision Detalle] DECIMAL(18,2),
        [Comision Por Mayor] DECIMAL(18,2),
        Configuracion VARCHAR(100)
    );

    -- CTE para numeración eficiente
    WITH DatosNumerados AS (
        SELECT
            ROW_NUMBER() OVER (ORDER BY ft.fecha_registro DESC, e.Imei ASC) as RowNum,
            E.ID_Equipo,
            e.Imei,
            M.Descripcion,
            E.Precio_Por_Mayor AS [Por Mayor],
            E.Precio_Detalle AS [Al Detalle],
            E.Costo_Equipo AS [Costo],
            df.total AS [Precio Vendido],
            ISNULL(tpc.descripcion_tipo_pagos, '') AS [Tipo Factura],
            ISNULL(E.Desbloqueado, '') AS Desb,
            ISNULL(df.Itbis, 0) AS Itbis,
            ISNULL(e.Nota_Adicional, '') AS Nota,
            ISNULL(al.Descripcion_Almacen, '') AS Descripcion_Almacen,
            ISNULL(cs.Nombres + ' ' + ISNULL(cs.Apellidos, ''), '') AS Suplidor,
            ISNULL(c.Nombres + ' ' + ISNULL(c.Apellidos, ''), '') AS Vendedor,
            ISNULL(NULLIF(LTRIM(RTRIM(co.Nombres + ' ' + ISNULL(co.Apellidos, ''))), ''), 'Cliente no encontrado') AS cliente,
            df.fecha_registro AS [Fecha facturado],
            ft.Numero_Factura AS Factura,
            E.Fecha_registro,
            ISNULL(e.Comision_Detalle, 0) AS [Comision Detalle],
            ISNULL(e.Comision_Por_Mayor, 0) AS [Comision Por Mayor],
            -- Rendimiento: la Configuracion no se calcula aqui (todas las filas); se llena despues solo para la pagina
            CAST(NULL AS VARCHAR(100)) AS Configuracion
        FROM Equipos e WITH(NOLOCK)
        INNER JOIN Modelos M WITH(NOLOCK) ON e.ID_Modelo = M.ID_Modelo
        INNER JOIN Detalle_Facturas df WITH(NOLOCK) ON e.Imei = df.ID_Equipo AND df.estado = 'A' AND df.ID_Tipo = 1
        -- Tarea 1.2: sin concatenar sobre Facturas; LiteralF = Literal (1 letra) + Numero_Factura
        INNER JOIN Facturas ft WITH(NOLOCK) ON ft.Numero_Factura = df.Numero_Factura
                                            AND ft.Literal = LEFT(df.LiteralF, 1)
                                            AND SUBSTRING(df.LiteralF, 2, 10) = CONVERT(VARCHAR(10), df.Numero_Factura)
                                            AND ft.estado = 'A' AND ft.ID_Tipo_Factura <> 3
        INNER JOIN Almacen_Cata al WITH(NOLOCK) ON E.ID_Almacen = al.ID_Almacen
        LEFT JOIN Vendedores v WITH(NOLOCK) ON v.ID_Vendedor = ft.ID_Vendedor
        LEFT JOIN Contactos c WITH(NOLOCK) ON c.ID_Contacto = v.ID_Contacto
        LEFT JOIN Clientes cl WITH(NOLOCK) ON cl.id_cliente = ft.id_cliente
        LEFT JOIN Contactos co WITH(NOLOCK) ON co.id_contacto = cl.id_contacto

        LEFT JOIN Suplidores su WITH(NOLOCK) ON su.id_suplidor = e.ID_Suplidor
        LEFT JOIN Contactos cs WITH(NOLOCK) ON cs.id_contacto = su.id_contacto
        LEFT JOIN tipos_pagos_cata tpc WITH(NOLOCK) ON tpc.id_tipo_pagos = ft.id_tipo_pagos
        WHERE e.disponible = 'N'
          AND ((@Almacen = 0) OR (E.ID_Almacen = @Almacen))
          AND ((@Imei = '') OR (e.Imei = @Imei))
          -- LIKE solo cuando el parametro tiene valor (con RECOMPILE el filtro vacio desaparece del plan)
          AND ((@Suplidor = '') OR (cs.Nombres + ' ' + ISNULL(cs.Apellidos, '') LIKE '%' + @Suplidor + '%'))
          AND ((@Vendedor = '') OR (c.Nombres + ' ' + ISNULL(c.Apellidos, '') LIKE '%' + @Vendedor + '%'))
          AND ((@ID_Modelo = 0) OR (M.ID_Modelo = @ID_Modelo))
          -- Telefono del cliente (EXISTS: un cliente con varios telefonos no duplica la venta)
          AND ((@Telefono = 0) OR EXISTS (SELECT 1 FROM Telefonos te WITH(NOLOCK)
                                           WHERE te.ID_Contacto = co.ID_Contacto AND te.Numero_Telefono = @Telefono))
          -- Buscando por IMEI se ignoran las fechas (se encuentra sin importar cuando se vendio)
          -- Tarea 1.2: rango sin CAST sobre la columna (mismo rango de dias que antes)
          AND (@Imei <> '' OR (
                ((@Fecha_factura_Inicial = '' OR @Fecha_factura_Final = '') OR (df.fecha_registro >= @FFacIni AND df.fecha_registro < @FFacFin))
            AND ((@Fecha_Inicio = '' OR @Fecha_Final = '') OR (e.Fecha_registro >= @FRegIni AND e.Fecha_registro < @FRegFin))
          ))
    )
    INSERT INTO #Resultado
    SELECT * FROM DatosNumerados
    OPTION (RECOMPILE);

    -- Calcular totales de manera eficiente
    DECLARE @TotalRegistros INT = (SELECT COUNT(*) FROM #Resultado);
    DECLARE @TotalInventario MONEY = (SELECT ISNULL(SUM([Costo]), 0) FROM #Resultado);
    DECLARE @TotalFacturado MONEY = (SELECT ISNULL(SUM([Precio Vendido]), 0) FROM #Resultado);
    DECLARE @TotalGanancia MONEY = (@TotalFacturado - @TotalInventario);
    DECLARE @TotalComisionDetalle MONEY = (SELECT ISNULL(SUM([Comision Detalle]), 0) FROM #Resultado);
    DECLARE @TotalComisionXMayor MONEY = (SELECT ISNULL(SUM([Comision Por Mayor]), 0) FROM #Resultado);
    DECLARE @TotalItbis MONEY = (SELECT ISNULL(SUM(Itbis), 0) FROM #Resultado);

    -- Rendimiento: configuracion solo para las filas de la pagina y solo si el modelo es del grupo Laptops (resto NULL)
    UPDATE R
       SET Configuracion = dbo.fn_Equipo_Configuracion_Texto(E.Imei)
      FROM #Resultado R
      INNER JOIN Equipos E ON E.ID_Equipo = R.ID_Equipo
      INNER JOIN Modelos M ON M.ID_Modelo = E.ID_Modelo
     WHERE R.RowNum > (@PageSize * (@PageIndex - 1))
       AND R.RowNum <= (@PageSize * @PageIndex)
       AND M.ID_Grupo = @ID_Grupo_Laptops;

    -- Retornar datos paginados
    SELECT
        *,
        TotalInventario = @TotalInventario,
        TotalFacturado = @TotalFacturado,
        TotalGanancia = @TotalGanancia,
        TotalComisionDetalle = @TotalComisionDetalle,
        TotalComisionXMayor = @TotalComisionXMayor,
        TotalItbis = @TotalItbis,
        Linea = (@PageSize * (@PageIndex - 1) + 1),
        Ultima_Linea = CASE WHEN (@PageSize * @PageIndex) > @TotalRegistros THEN @TotalRegistros ELSE (@PageSize * @PageIndex) END,
        Cantidad_Registros = @TotalRegistros
    FROM #Resultado
    WHERE RowNum > (@PageSize * (@PageIndex - 1))
      AND RowNum <= (@PageSize * @PageIndex)
    ORDER BY RowNum;

    DROP TABLE #Resultado;
END
GO

-- ---------- V1.2 Tablas #A (SP actual) y #B (SP nuevo): Pos = orden de llegada, columnas de texto ----------
-- Disponible devuelve 27 columnas; Vendidos devuelve 31. Se crean c01..cNN como NVARCHAR(4000).
IF OBJECT_ID('tempdb..#A') IS NOT NULL DROP TABLE #A;
IF OBJECT_ID('tempdb..#B') IS NOT NULL DROP TABLE #B;
CREATE TABLE #A (Pos INT IDENTITY(1,1));
CREATE TABLE #B (Pos INT IDENTITY(1,1));
GO

-- ---------- V1.3 Comparacion de DISPONIBLES: resultado completo (@PageSize grande), debe dar 0 diferencias ----------
-- Parametros reales: @PageIndex, @PageSize, @Almacen, @Suplidor, @Imei, @ID_Modelo, @Grupo, @ID_Marca, @Fecha_Inicio, @Fecha_Final
DECLARE @n INT = 27, @i INT = 1, @cols NVARCHAR(MAX) = '', @add NVARCHAR(MAX) = '';
WHILE @i <= @n
BEGIN
    SET @cols += CASE WHEN @i > 1 THEN ',' ELSE '' END + 'c' + RIGHT('0' + CAST(@i AS VARCHAR(3)), 2);
    SET @add  += CASE WHEN @i > 1 THEN ',' ELSE '' END + 'c' + RIGHT('0' + CAST(@i AS VARCHAR(3)), 2) + ' NVARCHAR(4000) NULL';
    SET @i += 1;
END
-- Filtros opcionales a editar (por defecto sin filtros), ejemplo: ', @Almacen = 1, @Grupo = 3'
DECLARE @pDisp NVARCHAR(MAX) = N'';
DECLARE @sql NVARCHAR(MAX);
TRUNCATE TABLE #A; TRUNCATE TABLE #B;
IF COL_LENGTH('tempdb..#A', 'c01') IS NULL
BEGIN
    SET @sql = N'ALTER TABLE #A ADD ' + @add + N'; ALTER TABLE #B ADD ' + @add + N';';
    EXEC (@sql);
END
SET @sql = N'INSERT #A (' + @cols + N') EXEC dbo.Proc_Equipo_Disponible_Consulta @PageIndex = 1, @PageSize = 1000000' + @pDisp + N';';
EXEC (@sql);
SET @sql = N'INSERT #B (' + @cols + N') EXEC #Disp_v2 @PageIndex = 1, @PageSize = 1000000' + @pDisp + N';';
EXEC (@sql);
SET @sql = N'
SELECT (SELECT COUNT(*) FROM #A) AS Filas_Actual, (SELECT COUNT(*) FROM #B) AS Filas_Nuevo;
SELECT COUNT(*) AS Solo_En_Actual FROM (SELECT ' + @cols + N' FROM #A EXCEPT SELECT ' + @cols + N' FROM #B) x;
SELECT COUNT(*) AS Solo_En_Nuevo  FROM (SELECT ' + @cols + N' FROM #B EXCEPT SELECT ' + @cols + N' FROM #A) x;
-- Orden: la columna c01 (numero) debe coincidir fila a fila
SELECT COUNT(*) AS Filas_Con_Orden_Distinto FROM #A a JOIN #B b ON b.Pos = a.Pos WHERE ISNULL(a.c01,'''') <> ISNULL(b.c01,'''');';
EXEC (@sql);
-- Esperado: Filas_Actual = Filas_Nuevo; los tres conteos siguientes en 0.
GO

-- ---------- V1.3b Comparacion de VENDIDOS ----------
-- Parametros reales: @PageIndex, @PageSize, @Almacen, @Imei, @Telefono, @Suplidor, @Vendedor, @ID_Modelo,
--                    @Fecha_factura_Inicial, @Fecha_factura_Final, @Fecha_Inicio, @Fecha_Final
DROP TABLE #A; DROP TABLE #B;
CREATE TABLE #A (Pos INT IDENTITY(1,1));
CREATE TABLE #B (Pos INT IDENTITY(1,1));
DECLARE @n INT = 31, @i INT = 1, @cols NVARCHAR(MAX) = '', @add NVARCHAR(MAX) = '';
WHILE @i <= @n
BEGIN
    SET @cols += CASE WHEN @i > 1 THEN ',' ELSE '' END + 'c' + RIGHT('0' + CAST(@i AS VARCHAR(3)), 2);
    SET @add  += CASE WHEN @i > 1 THEN ',' ELSE '' END + 'c' + RIGHT('0' + CAST(@i AS VARCHAR(3)), 2) + ' NVARCHAR(4000) NULL';
    SET @i += 1;
END
-- Rango de fechas recomendado para no traer todo el historial, ejemplo:
--   N', @Fecha_factura_Inicial = ''2026-11-01'', @Fecha_factura_Final = ''2026-11-30'''
DECLARE @pVend NVARCHAR(MAX) = N'';
DECLARE @sql NVARCHAR(MAX);
SET @sql = N'ALTER TABLE #A ADD ' + @add + N'; ALTER TABLE #B ADD ' + @add + N';';
EXEC (@sql);
SET @sql = N'INSERT #A (' + @cols + N') EXEC dbo.Proc_Equipo_Consulta_Vendidos @PageIndex = 1, @PageSize = 1000000' + @pVend + N';';
EXEC (@sql);
SET @sql = N'INSERT #B (' + @cols + N') EXEC #Vend_v2 @PageIndex = 1, @PageSize = 1000000' + @pVend + N';';
EXEC (@sql);
-- Columnas: c01 RowNum, c02 ID_Equipo, ... c22 Configuracion, c23..c28 totales, c29 Linea, c30 Ultima_Linea, c31 Cantidad_Registros
SET @sql = N'
SELECT (SELECT COUNT(*) FROM #A) AS Filas_Actual, (SELECT COUNT(*) FROM #B) AS Filas_Nuevo;
SELECT COUNT(*) AS Solo_En_Actual FROM (SELECT ' + @cols + N' FROM #A EXCEPT SELECT ' + @cols + N' FROM #B) x;
SELECT COUNT(*) AS Solo_En_Nuevo  FROM (SELECT ' + @cols + N' FROM #B EXCEPT SELECT ' + @cols + N' FROM #A) x;
SELECT COUNT(*) AS Filas_Con_Orden_Distinto FROM #A a JOIN #B b ON b.Pos = a.Pos WHERE ISNULL(a.c02,'''') <> ISNULL(b.c02,'''');';
EXEC (@sql);
-- Esperado: Filas_Actual = Filas_Nuevo; los tres conteos siguientes en 0.
GO

-- ---------- V1.4 Tiempos y llamadas a la funcion con una pagina normal (@PageIndex = 1, @PageSize = 10) ----------
-- Requiere permiso VIEW DATABASE STATE. Si la funcion se "inlinea" (SQL 2019+) o no esta en cache, puede no aparecer: usar entonces Query Store.
IF OBJECT_ID('tempdb..#Fn') IS NOT NULL DROP TABLE #Fn;
CREATE TABLE #Fn (Id INT IDENTITY(1,1), Etapa VARCHAR(40), Llamadas BIGINT);
DECLARE @fid INT = OBJECT_ID('dbo.fn_Equipo_Configuracion_Texto');

SET STATISTICS TIME ON;
INSERT #Fn (Etapa, Llamadas) SELECT 'inicio', ISNULL((SELECT SUM(execution_count) FROM sys.dm_exec_function_stats WHERE database_id = DB_ID() AND object_id = @fid), 0);

EXEC dbo.Proc_Equipo_Disponible_Consulta @PageIndex = 1, @PageSize = 10;
INSERT #Fn (Etapa, Llamadas) SELECT 'Disponible actual', ISNULL((SELECT SUM(execution_count) FROM sys.dm_exec_function_stats WHERE database_id = DB_ID() AND object_id = @fid), 0);

EXEC #Disp_v2 @PageIndex = 1, @PageSize = 10;
INSERT #Fn (Etapa, Llamadas) SELECT 'Disponible nuevo', ISNULL((SELECT SUM(execution_count) FROM sys.dm_exec_function_stats WHERE database_id = DB_ID() AND object_id = @fid), 0);

EXEC dbo.Proc_Equipo_Consulta_Vendidos @PageIndex = 1, @PageSize = 10;
INSERT #Fn (Etapa, Llamadas) SELECT 'Vendidos actual', ISNULL((SELECT SUM(execution_count) FROM sys.dm_exec_function_stats WHERE database_id = DB_ID() AND object_id = @fid), 0);

EXEC #Vend_v2 @PageIndex = 1, @PageSize = 10;
INSERT #Fn (Etapa, Llamadas) SELECT 'Vendidos nuevo', ISNULL((SELECT SUM(execution_count) FROM sys.dm_exec_function_stats WHERE database_id = DB_ID() AND object_id = @fid), 0);
SET STATISTICS TIME OFF;

-- Llamadas a la funcion por cada ejecucion (diferencia con la etapa anterior). Esperado: las "nuevo" como maximo 10.
SELECT f.Etapa, f.Llamadas - p.Llamadas AS Llamadas_A_La_Funcion
  FROM #Fn f JOIN #Fn p ON p.Id = f.Id - 1
 ORDER BY f.Id;
-- Los tiempos (CPU / transcurrido) de cada EXEC salen en la pestana Mensajes, en el mismo orden.
GO

-- ============================================================
-- V.2 (Tarea 1.1, seccion 3): ejecutar ANTES de aplicar la seccion 3, en la misma ventana, por lotes en orden: V2.1, V2.2, V2.3.
-- #Util_v2 es TEMPORAL (solo existe en esa sesion); dbo.Ver_Utilidades_Abonos_Credito_Detalle es la version vigente en la base.
-- ============================================================

-- ---------- V2.1 Procedimiento temporal con el cuerpo NUEVO ----------
IF OBJECT_ID('tempdb..#Util_v2') IS NOT NULL DROP PROCEDURE #Util_v2;
GO
CREATE PROCEDURE #Util_v2
    @Sucursal INT = NULL,
    @Fecha_Inicio DATETIME,
    @Fecha_Final DATETIME,
    @Vendedor INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        hp.Id, hp.id_Cliente_Suplidor, hp.Fecha_registro, hp.Total_Abono,
        hp.Monto_Retencion_Tarjeta, hp.Pendiente, hp.Usuario, hp.Nota,
        ft.Numero_Factura, ft.literal AS Literal, ft.ID_Sucursal, ft.ID_Cliente, ft.Total, ft.Itbis
    INTO #Abonos
    FROM dbo.Historio_Pagos hp
    INNER JOIN dbo.Facturas ft
        ON ft.Numero_Factura = hp.Numero_factura
       AND ft.ID_Sucursal = hp.Id_Sucursal
       AND ft.ID_Cliente = hp.id_Cliente_Suplidor
    WHERE ft.Estado = 'A'
      AND ft.ID_Tipo_Pagos = 2
      AND ft.ID_Tipo_Factura <> 3
      AND (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
      AND hp.Id_Sucursal = COALESCE(@Sucursal, hp.Id_Sucursal)
      AND hp.Total_Abono > 0
      AND hp.Fecha_registro >= CONVERT(DATE, @Fecha_Inicio)
      AND hp.Fecha_registro < DATEADD(DAY, 1, CONVERT(DATE, @Fecha_Final))
    OPTION (RECOMPILE);

    SELECT hp.Id, hp.Numero_factura, hp.Id_Sucursal, hp.id_Cliente_Suplidor,
           hp.Fecha_registro, hp.Pendiente, hp.Monto_Retencion_Tarjeta
    INTO #Pagos
    FROM dbo.Historio_Pagos hp
    WHERE hp.Estado = 'A'
      AND EXISTS (SELECT 1 FROM #Abonos a
                  WHERE a.Numero_Factura = hp.Numero_factura
                    AND a.ID_Sucursal = hp.Id_Sucursal
                    AND a.ID_Cliente = hp.id_Cliente_Suplidor);
    CREATE CLUSTERED INDEX IX_Pagos ON #Pagos (Numero_factura, Id_Sucursal, id_Cliente_Suplidor, Id);

    SELECT df.Numero_Factura, df.LiteralF, df.Costo_Equipo
    INTO #Detalle
    FROM dbo.Detalle_Facturas df
    WHERE df.Estado = 'A'
      AND EXISTS (SELECT 1 FROM #Abonos a
                  WHERE a.Numero_Factura = df.Numero_Factura
                    AND df.LiteralF = a.Literal + CONVERT(VARCHAR(10), a.Numero_Factura));
    CREATE CLUSTERED INDEX IX_Detalle ON #Detalle (Numero_Factura, LiteralF);

    SELECT
        a.Id,
        a.id_Cliente_Suplidor AS IdCliente,
        COALESCE(
            NULLIF(LTRIM(RTRIM(CONCAT(COALESCE(co.Nombres, ''), ' ', COALESCE(co.Apellidos, '')))), ''),
            CONCAT('Cliente #', a.id_Cliente_Suplidor)
        ) AS Cliente,
        a.Numero_Factura AS NumeroFactura,
        a.Fecha_registro AS FechaAbono,
        TRY_CONVERT(DECIMAL(18, 2), a.Total_Abono) AS MontoAbono,
        CONVERT(DECIMAL(18, 2), a.Monto_Retencion_Tarjeta) AS RetencionAbono,
        CONVERT(DECIMAL(18, 2), CASE WHEN a.Pendiente <= 0 THEN retFactura.Retencion ELSE 0 END) AS RetencionFactura,
        CASE WHEN COALESCE(saldoActual.Pendiente, a.Pendiente, 0) <= 0 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS FacturaSaldada,
        CASE WHEN a.Pendiente <= 0 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS EsAbonoQueSaldaFactura,
        costo.CostoFactura,
        CONVERT(DECIMAL(18, 2), a.Total) AS TotalFactura,
        CONVERT(DECIMAL(18, 2), CASE
            WHEN a.Pendiente <= 0 THEN a.Total - a.Itbis - costo.CostoFactura
            ELSE 0
        END) AS GananciaAbono,
        a.Usuario,
        a.Nota
    FROM #Abonos a
    LEFT JOIN dbo.Clientes cl ON cl.ID_Cliente = a.ID_Cliente
    LEFT JOIN dbo.Contactos co ON co.ID_Contacto = cl.ID_Contacto
    OUTER APPLY (
        SELECT COALESCE(SUM(COALESCE(d.Costo_Equipo, 0)), 0) AS CostoFactura
        FROM #Detalle d
        WHERE d.Numero_Factura = a.Numero_Factura
          AND d.LiteralF = a.Literal + CONVERT(VARCHAR(10), a.Numero_Factura)
    ) costo
    OUTER APPLY (
        SELECT TOP (1) p.Pendiente
        FROM #Pagos p
        WHERE p.Numero_factura = a.Numero_Factura
          AND p.Id_Sucursal = a.ID_Sucursal
          AND p.id_Cliente_Suplidor = a.ID_Cliente
        ORDER BY p.Fecha_registro DESC, p.Id DESC
    ) saldoActual
    OUTER APPLY (
        SELECT COALESCE(SUM(COALESCE(p.Monto_Retencion_Tarjeta, 0)), 0) AS Retencion
        FROM #Pagos p
        WHERE p.Numero_factura = a.Numero_Factura
          AND p.Id_Sucursal = a.ID_Sucursal
          AND p.id_Cliente_Suplidor = a.ID_Cliente
          AND p.Id <= a.Id
    ) retFactura
    ORDER BY a.Fecha_registro DESC, a.Id DESC;
END;
GO

-- ---------- V2.2 Tablas #UA (SP actual) y #UB (SP nuevo) tipadas ----------
IF OBJECT_ID('tempdb..#UA') IS NOT NULL DROP TABLE #UA;
IF OBJECT_ID('tempdb..#UB') IS NOT NULL DROP TABLE #UB;
CREATE TABLE #UA (Pos INT IDENTITY(1,1), Id INT, IdCliente INT, Cliente NVARCHAR(4000), NumeroFactura INT, FechaAbono DATETIME,
    MontoAbono DECIMAL(18,2), RetencionAbono DECIMAL(18,2), RetencionFactura DECIMAL(18,2), FacturaSaldada BIT,
    EsAbonoQueSaldaFactura BIT, CostoFactura MONEY, TotalFactura DECIMAL(18,2), GananciaAbono DECIMAL(18,2),
    Usuario NVARCHAR(4000), Nota NVARCHAR(4000));
CREATE TABLE #UB (Pos INT IDENTITY(1,1), Id INT, IdCliente INT, Cliente NVARCHAR(4000), NumeroFactura INT, FechaAbono DATETIME,
    MontoAbono DECIMAL(18,2), RetencionAbono DECIMAL(18,2), RetencionFactura DECIMAL(18,2), FacturaSaldada BIT,
    EsAbonoQueSaldaFactura BIT, CostoFactura MONEY, TotalFactura DECIMAL(18,2), GananciaAbono DECIMAL(18,2),
    Usuario NVARCHAR(4000), Nota NVARCHAR(4000));
GO

-- Bloque reutilizable: repetir cambiando @Suc, @Ven y con un mes normal (ej. '2026-11-01' a '2026-11-30').
-- Esperado: Filas_Actual = Filas_Nuevo; Solo_En_Actual, Solo_En_Nuevo y Filas_Con_Orden_Distinto en 0.
DECLARE @FI DATETIME = '2020-01-01', @FF DATETIME = '2026-12-31', @Suc INT = NULL, @Ven INT = NULL;
TRUNCATE TABLE #UA; TRUNCATE TABLE #UB;
INSERT #UA (Id, IdCliente, Cliente, NumeroFactura, FechaAbono, MontoAbono, RetencionAbono, RetencionFactura, FacturaSaldada,
            EsAbonoQueSaldaFactura, CostoFactura, TotalFactura, GananciaAbono, Usuario, Nota)
EXEC dbo.Ver_Utilidades_Abonos_Credito_Detalle @Sucursal = @Suc, @Fecha_Inicio = @FI, @Fecha_Final = @FF, @Vendedor = @Ven;
INSERT #UB (Id, IdCliente, Cliente, NumeroFactura, FechaAbono, MontoAbono, RetencionAbono, RetencionFactura, FacturaSaldada,
            EsAbonoQueSaldaFactura, CostoFactura, TotalFactura, GananciaAbono, Usuario, Nota)
EXEC #Util_v2 @Sucursal = @Suc, @Fecha_Inicio = @FI, @Fecha_Final = @FF, @Vendedor = @Ven;
SELECT (SELECT COUNT(*) FROM #UA) AS Filas_Actual, (SELECT COUNT(*) FROM #UB) AS Filas_Nuevo;
SELECT COUNT(*) AS Solo_En_Actual FROM (
    SELECT Id, IdCliente, Cliente, NumeroFactura, FechaAbono, MontoAbono, RetencionAbono, RetencionFactura, FacturaSaldada,
           EsAbonoQueSaldaFactura, CostoFactura, TotalFactura, GananciaAbono, Usuario, Nota FROM #UA
    EXCEPT
    SELECT Id, IdCliente, Cliente, NumeroFactura, FechaAbono, MontoAbono, RetencionAbono, RetencionFactura, FacturaSaldada,
           EsAbonoQueSaldaFactura, CostoFactura, TotalFactura, GananciaAbono, Usuario, Nota FROM #UB) x;
SELECT COUNT(*) AS Solo_En_Nuevo FROM (
    SELECT Id, IdCliente, Cliente, NumeroFactura, FechaAbono, MontoAbono, RetencionAbono, RetencionFactura, FacturaSaldada,
           EsAbonoQueSaldaFactura, CostoFactura, TotalFactura, GananciaAbono, Usuario, Nota FROM #UB
    EXCEPT
    SELECT Id, IdCliente, Cliente, NumeroFactura, FechaAbono, MontoAbono, RetencionAbono, RetencionFactura, FacturaSaldada,
           EsAbonoQueSaldaFactura, CostoFactura, TotalFactura, GananciaAbono, Usuario, Nota FROM #UA) x;
SELECT COUNT(*) AS Filas_Con_Orden_Distinto FROM #UA a JOIN #UB b ON b.Pos = a.Pos WHERE ISNULL(a.Id, -1) <> ISNULL(b.Id, -1);
GO

-- ---------- V2.3 Tiempos: comparar lecturas logicas y tiempo en la pestana Mensajes (actual primero, nuevo despues) ----------
SET STATISTICS IO, TIME ON;
EXEC dbo.Ver_Utilidades_Abonos_Credito_Detalle @Sucursal = NULL, @Fecha_Inicio = '2026-11-01', @Fecha_Final = '2026-11-30', @Vendedor = NULL;
EXEC #Util_v2 @Sucursal = NULL, @Fecha_Inicio = '2026-11-01', @Fecha_Final = '2026-11-30', @Vendedor = NULL;
SET STATISTICS IO, TIME OFF;
GO
-- ============================================================
-- V.3 (Tarea 1.3, seccion 4): ejecutar ANTES de aplicar la seccion 4, en la misma ventana, por lotes en orden: V3.1, V3.2, V3.3.
-- #UtilPrecio_v2 es TEMPORAL (solo existe en esa sesion); dbo.Ver_Utilidades_Precio_Detalle es la version vigente en la base.
-- ============================================================

-- ---------- V3.1 Procedimiento temporal con el cuerpo NUEVO ----------
IF OBJECT_ID('tempdb..#UtilPrecio_v2') IS NOT NULL DROP PROCEDURE #UtilPrecio_v2;
GO
CREATE PROCEDURE #UtilPrecio_v2
@Sucursal int = null,
@Fecha_Inicio datetime,
@Fecha_Final datetime,
@Vendedor int = null
as
begin
Set DateFormat MDY
    SET NOCOUNT ON;

    -- 1. Facturas del periodo con los filtros comunes (una sola lectura de Facturas)
    select f.Numero_Factura, f.Literal, f.ID_Tipo_Factura, f.Monto_Retencion_Tarjeta,
           f.Literal + convert(varchar(10), f.Numero_Factura) as LiteralF
      into #F
      from dbo.Facturas f
     where f.Estado = 'A'
       and f.ID_Tipo_Pagos <> 2
       and f.ID_Tipo_Factura <> 3
       and f.ID_Sucursal = coalesce(@Sucursal, f.ID_Sucursal)
       and (@Vendedor IS NULL OR f.ID_Vendedor = @Vendedor)
       and f.Fecha_registro >= convert(date, @Fecha_Inicio) and f.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
    option (recompile);

    -- 2. Detalle activo de esas facturas (una sola lectura de Detalle_Facturas).
    --    ID_Equipo_Num: solo accesorios y desbloqueos (ID numerico); un serial con letras no rompe la conversion.
    select df.Numero_Factura, df.ID_Equipo, df.ID_Tipo, df.cantidad, df.Total, df.Itbis, df.Costo_Equipo,
           f.ID_Tipo_Factura,
           case when df.ID_Tipo in (2, 5) then try_convert(bigint, df.ID_Equipo) end as ID_Equipo_Num
      into #D
      from dbo.Detalle_Facturas df
     inner join #F f on df.Numero_Factura = f.Numero_Factura
                    and df.literalF = f.LiteralF
     where df.Estado = 'A'
       and df.ID_Tipo in (1, 2, 3, 4, 5);

    -- 3. Resultado: una fila, mismas columnas y mismo orden que la version vigente
	select * from
(
    --Ganancia en Equipo
    select
        coalesce(sum(coalesce(d.costo_equipo, 0)), 0) as Costo_Equipos,
        coalesce(sum(d.total), 0) as Venta_Equipos,
        coalesce(sum(coalesce(d.Itbis, 0)), 0) as Itbis_Equipos,
        coalesce(sum(d.total - coalesce(d.costo_equipo, 0) - coalesce(d.Itbis, 0)), 0) as Ganancia_Equipos
    from #D d
    where d.ID_Tipo = 1
) as EQUIPOS
	, (
		--Ganancia en Accesorio
		select coalesce(sum(coalesce(ac.costo_equipo, 0) * d.cantidad), 0)                                         as Costo_Accesorios
			 , coalesce(sum(d.total), 0)                                                                            as Venta_Accesorios
			 , coalesce(sum(coalesce(d.Itbis, 0)), 0)                                                               as Itbis_Accesorios
			 , coalesce(sum(d.total - (coalesce(ac.costo_equipo, 0) * d.cantidad) - coalesce(d.Itbis, 0)), 0)     as Ganancia_Accesorios
		  from #D d
		 inner join Accesorios ac on ac.id_accesorio = d.ID_Equipo_Num
		 where d.ID_Tipo = 2) as ACCESORIOS
	, (
		--Ganancia en reparaciones (una reparacion por linea: por ID_Reparacion o por Imei)
		select coalesce(sum(coalesce(rp.Costo, 0) * coalesce(d.cantidad, 1)), 0)                                              as Costo_Reparaciones
			 , coalesce(sum(d.Total), 0)                                                                                      as Venta_Reparaciones
			 , coalesce(sum(coalesce(d.Itbis, 0)), 0)                                                                         as Itbis_Reparaciones
			 , coalesce(sum(d.Total - coalesce(rp.Costo, 0) * coalesce(d.cantidad, 1) - coalesce(d.Itbis, 0)), 0)           as Ganancia_Reparaciones
		  from #D d
		 cross apply (select top (1) r.Costo
		                from dbo.Reparaciones r
		               where r.Numero_Factura = d.Numero_Factura
		                 and r.Estado = 'A'
		                 and (d.ID_Equipo = convert(varchar(30), r.ID_Reparacion) or d.ID_Equipo = convert(varchar(30), r.Imei))
		               order by case when d.ID_Equipo = convert(varchar(30), r.ID_Reparacion) then 0 else 1 end, r.ID_Reparacion) rp
		 where d.ID_Tipo in (3, 4)
		   and d.ID_Tipo_Factura = 4) as REPARACIONES
	, (
		--Ganancia en desbloqueo (logica sin cambios; pendiente de revisar)
		select coalesce(sum(dd.SubTotal * d.cantidad), 0)                       as Costo_Desbloqueos
			 , coalesce(sum(d.total), 0)                                         as Venta_Desbloqueos
			 , coalesce(sum(d.Itbis), 0)                                         as Itbis_Desbloqueos
			 , coalesce(sum(d.total - (dd.SubTotal * d.cantidad) - d.Itbis), 0)  as Ganancia_Desbloqueos
		  from #D d
		 inner join dbo.Desbloqueos dd on dd.ID_Desbloqueos = d.ID_Equipo_Num
		                              and dd.numero_factura = d.Numero_Factura
		                              and dd.Estado = 'A'
		 where d.ID_Tipo = 5) as DESBLOQUEOS
	, (
		-- Abonos recibidos durante el período en facturas a crédito.
		-- Se presentan por separado; no se suman las ventas completas ni se atribuyen a una categoría.
		-- Con vendedor: cuentan para el vendedor de la factura.
		select coalesce(sum(try_convert(decimal(18, 2), hp.Total_Abono)), 0) as Abonos_Credito
		  from dbo.Historio_Pagos hp
		 inner join dbo.Facturas ft
		    on ft.Numero_Factura = hp.Numero_factura
		   and ft.ID_Sucursal = hp.Id_Sucursal
		   and ft.ID_Cliente = hp.id_Cliente_Suplidor
		 where ft.Estado = 'A'
		   and ft.ID_Tipo_Pagos = 2
		   and ft.ID_Tipo_Factura <> 3
		   and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		   and hp.Id_Sucursal = coalesce(@Sucursal, hp.Id_Sucursal)
		   and hp.Total_Abono > 0
		   and hp.Fecha_registro >= convert(date, @Fecha_Inicio) and hp.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
	) as ABONOS_CREDITO
	, (
		-- Retencion de tarjeta de las facturas de venta del periodo (a nivel de factura, sin prorrateo)
		select coalesce(sum(f.Monto_Retencion_Tarjeta), 0) as Retencion_Tarjeta
		  from #F f
	) as RETENCION
end
GO

-- ---------- V3.2 Tablas #PA (SP actual) y #PB (SP nuevo) tipadas ----------
IF OBJECT_ID('tempdb..#PA') IS NOT NULL DROP TABLE #PA;
IF OBJECT_ID('tempdb..#PB') IS NOT NULL DROP TABLE #PB;
CREATE TABLE #PA (Pos INT IDENTITY(1,1), Costo_Equipos MONEY, Venta_Equipos MONEY, Itbis_Equipos MONEY, Ganancia_Equipos MONEY, Costo_Accesorios MONEY, Venta_Accesorios MONEY, Itbis_Accesorios MONEY, Ganancia_Accesorios MONEY, Costo_Reparaciones MONEY, Venta_Reparaciones MONEY, Itbis_Reparaciones MONEY, Ganancia_Reparaciones MONEY, Costo_Desbloqueos MONEY, Venta_Desbloqueos MONEY, Itbis_Desbloqueos MONEY, Ganancia_Desbloqueos MONEY,
    Abonos_Credito DECIMAL(38,2), Retencion_Tarjeta DECIMAL(38,2));
CREATE TABLE #PB (Pos INT IDENTITY(1,1), Costo_Equipos MONEY, Venta_Equipos MONEY, Itbis_Equipos MONEY, Ganancia_Equipos MONEY, Costo_Accesorios MONEY, Venta_Accesorios MONEY, Itbis_Accesorios MONEY, Ganancia_Accesorios MONEY, Costo_Reparaciones MONEY, Venta_Reparaciones MONEY, Itbis_Reparaciones MONEY, Ganancia_Reparaciones MONEY, Costo_Desbloqueos MONEY, Venta_Desbloqueos MONEY, Itbis_Desbloqueos MONEY, Ganancia_Desbloqueos MONEY,
    Abonos_Credito DECIMAL(38,2), Retencion_Tarjeta DECIMAL(38,2));
GO

-- Bloque reutilizable: repetir con un mes normal (ej. '2026-11-01' a '2026-11-30'), con una sucursal (@Suc) y con un vendedor (@Ven).
-- Esperado: Diferencias = 0 (EXCEPT en ambos sentidos) y las dos filas mostradas iguales.
DECLARE @FI DATETIME = '2020-01-01', @FF DATETIME = '2026-12-31', @Suc INT = NULL, @Ven INT = NULL;
TRUNCATE TABLE #PA; TRUNCATE TABLE #PB;
INSERT #PA (Costo_Equipos, Venta_Equipos, Itbis_Equipos, Ganancia_Equipos, Costo_Accesorios, Venta_Accesorios, Itbis_Accesorios, Ganancia_Accesorios, Costo_Reparaciones, Venta_Reparaciones, Itbis_Reparaciones, Ganancia_Reparaciones, Costo_Desbloqueos, Venta_Desbloqueos, Itbis_Desbloqueos, Ganancia_Desbloqueos, Abonos_Credito, Retencion_Tarjeta)
EXEC dbo.Ver_Utilidades_Precio_Detalle @Sucursal = @Suc, @Fecha_Inicio = @FI, @Fecha_Final = @FF, @Vendedor = @Ven;
INSERT #PB (Costo_Equipos, Venta_Equipos, Itbis_Equipos, Ganancia_Equipos, Costo_Accesorios, Venta_Accesorios, Itbis_Accesorios, Ganancia_Accesorios, Costo_Reparaciones, Venta_Reparaciones, Itbis_Reparaciones, Ganancia_Reparaciones, Costo_Desbloqueos, Venta_Desbloqueos, Itbis_Desbloqueos, Ganancia_Desbloqueos, Abonos_Credito, Retencion_Tarjeta)
EXEC #UtilPrecio_v2 @Sucursal = @Suc, @Fecha_Inicio = @FI, @Fecha_Final = @FF, @Vendedor = @Ven;
SELECT 'Actual' AS Origen, * FROM #PA;
SELECT 'Nuevo' AS Origen, * FROM #PB;
SELECT (SELECT COUNT(*) FROM (SELECT Costo_Equipos, Venta_Equipos, Itbis_Equipos, Ganancia_Equipos, Costo_Accesorios, Venta_Accesorios, Itbis_Accesorios, Ganancia_Accesorios, Costo_Reparaciones, Venta_Reparaciones, Itbis_Reparaciones, Ganancia_Reparaciones, Costo_Desbloqueos, Venta_Desbloqueos, Itbis_Desbloqueos, Ganancia_Desbloqueos, Abonos_Credito, Retencion_Tarjeta FROM #PA EXCEPT SELECT Costo_Equipos, Venta_Equipos, Itbis_Equipos, Ganancia_Equipos, Costo_Accesorios, Venta_Accesorios, Itbis_Accesorios, Ganancia_Accesorios, Costo_Reparaciones, Venta_Reparaciones, Itbis_Reparaciones, Ganancia_Reparaciones, Costo_Desbloqueos, Venta_Desbloqueos, Itbis_Desbloqueos, Ganancia_Desbloqueos, Abonos_Credito, Retencion_Tarjeta FROM #PB) x)
     + (SELECT COUNT(*) FROM (SELECT Costo_Equipos, Venta_Equipos, Itbis_Equipos, Ganancia_Equipos, Costo_Accesorios, Venta_Accesorios, Itbis_Accesorios, Ganancia_Accesorios, Costo_Reparaciones, Venta_Reparaciones, Itbis_Reparaciones, Ganancia_Reparaciones, Costo_Desbloqueos, Venta_Desbloqueos, Itbis_Desbloqueos, Ganancia_Desbloqueos, Abonos_Credito, Retencion_Tarjeta FROM #PB EXCEPT SELECT Costo_Equipos, Venta_Equipos, Itbis_Equipos, Ganancia_Equipos, Costo_Accesorios, Venta_Accesorios, Itbis_Accesorios, Ganancia_Accesorios, Costo_Reparaciones, Venta_Reparaciones, Itbis_Reparaciones, Ganancia_Reparaciones, Costo_Desbloqueos, Venta_Desbloqueos, Itbis_Desbloqueos, Ganancia_Desbloqueos, Abonos_Credito, Retencion_Tarjeta FROM #PA) y) AS Diferencias;
GO

-- ---------- V3.3 Tiempos: comparar lecturas logicas y tiempo en la pestana Mensajes (actual primero, nuevo despues) ----------
SET STATISTICS IO, TIME ON;
EXEC dbo.Ver_Utilidades_Precio_Detalle @Sucursal = NULL, @Fecha_Inicio = '2026-11-01', @Fecha_Final = '2026-11-30', @Vendedor = NULL;
EXEC #UtilPrecio_v2 @Sucursal = NULL, @Fecha_Inicio = '2026-11-01', @Fecha_Final = '2026-11-30', @Vendedor = NULL;
SET STATISTICS IO, TIME OFF;
GO
*/
