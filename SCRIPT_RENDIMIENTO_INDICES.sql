-- ============================================================
-- SCRIPT_RENDIMIENTO_INDICES.sql
-- Plan de rendimiento, Fase 2 (docs/PLAN_RENDIMIENTO_GAPMOVILES.md): indices de apoyo.
-- No modifica ningun SP ni datos: solo crea indices no clustered.
--
-- Orden de ejecucion: DE NOCHE. Primero GAPMOVILES_E; luego principal y espejo de TODAS las empresas.
-- Idempotente: cada indice se crea solo si no existe uno con ese nombre en esa tabla.
-- Si a la tabla le falta una columna (esquema distinto en alguna empresa), ese indice se salta y se avisa.
--
-- ONLINE: se intenta con ONLINE = ON (Azure SQL Database lo admite); si la edicion no lo admite,
-- se repite con ONLINE = OFF. Con OFF la tabla queda bloqueada mientras se crea el indice
-- (segundos con estos tamanos), por eso se corre de noche.
--
-- Indices:
--   1) IX_Detalle_Facturas_Factura   Detalle_Facturas (Numero_Factura, LiteralF)
--   2) IX_Detalle_Facturas_Equipo    Detalle_Facturas (ID_Equipo)
--   3) IX_Historio_Pagos_Factura     Historio_Pagos (Numero_factura, Id_Sucursal, id_Cliente_Suplidor)
--   4) IX_Historio_Pagos_Fecha       Historio_Pagos (Fecha_registro)
--   5) IX_Facturas_Fecha             Facturas (Fecha_Registro)
--   6) IX_Equipos_Disponible_Almacen Equipos (Disponible, ID_Almacen)
-- Al final (comentada): consulta de verificacion con los indices creados y su tamano en MB.
-- Fecha: 2026-12-01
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
