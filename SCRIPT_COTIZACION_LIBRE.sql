-- ============================================================
-- SCRIPT_COTIZACION_LIBRE.sql
-- Plan: docs/PLAN_COTIZACION_LIBRE.md (Parte 1 - SQL). Cotizacion con articulos libres (no vinculados al inventario).
-- UN SOLO SCRIPT. Se corre UNA vez en cada base: primero la base de pruebas; al desplegar, principal y espejo
-- de cada empresa. En Azure no hay USE: conectar SSMS a cada base y ejecutar el archivo completo.
-- Al inicio imprime el nombre de la base en Mensajes para confirmar.
-- Idempotente: se puede volver a correr sin romper nada (fila con IF NOT EXISTS; SP con CREATE OR ALTER).
-- Orden al desplegar: este script -> API (Parte 2) -> front (Parte 3). Sin el API y el front nuevos nadie envia
-- el tipo 6, asi que el script se puede aplicar antes sin cambiar el comportamiento actual.
--
-- Secciones:
--   1) Tipos_Cata: tipo 6 "Libre" (Detalle_Cotizacion.ID_Tipo tiene FK a Tipos_Cata; sin la fila el INSERT falla)
--   2) Detalle_Cotizacion_Insert: bloque nuevo para el tipo 6. Los bloques de tipo 1 y 2 quedan identicos.
--   V) Verificaciones (COMENTADAS): solo lectura y una prueba con ROLLBACK para la base de pruebas.
--
-- Revisado antes de escribir (solo lectura, 12 bases, 04/12/2026):
--   * Tipos_Cata tiene 1 Equipo, 2 Accesorio, 3 Reparacion, 4 Desbloqueo; el 5 y el 6 no existen.
--     El 5 no se usa porque el codigo ya lo trata como desbloqueo (Utilidades); por eso el libre es el 6.
--   * Detalle_Cotizacion_Insert es identico en las 12 bases y al de UPDATE_Detalle_Cotizacion_Insert_Sucursal.sql.
--   * Consulta, reimpresion (Detalle_Cotizacion_Consulta_PorCodigo) y cancelacion (Cotizacion_Cancelar) no filtran
--     por tipo ni hacen JOIN con Equipos/Accesorios: no necesitan cambios.
--   * Las cotizaciones no se replican a la espejo; la espejo lleva el mismo script para quedar igual.
-- Fecha: 2026-12-04
-- ============================================================
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO
PRINT 'Base: ' + DB_NAME() + '  (' + CONVERT(VARCHAR(19), GETDATE(), 120) + ')';
GO

-- ============================================================
-- SECCION 1: dbo.Tipos_Cata - tipo 6 "Libre"
-- Si el 6 ya existe con otra descripcion, se detiene y no aplica la seccion 2 (revisar antes de seguir).
-- ============================================================
IF EXISTS (SELECT 1 FROM dbo.Tipos_Cata WHERE ID_Tipo = 6 AND LTRIM(RTRIM(Descripcion_Tipo)) <> 'Libre')
BEGIN
    RAISERROR('Tipos_Cata ya tiene el ID_Tipo 6 con otra descripcion. No se aplico nada; revisar antes de continuar.', 16, 1);
    SET NOEXEC ON;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Tipos_Cata WHERE ID_Tipo = 6)
BEGIN
    BEGIN TRY
        BEGIN TRANSACTION;

        SET IDENTITY_INSERT dbo.Tipos_Cata ON;

        INSERT INTO dbo.Tipos_Cata (ID_Tipo, Descripcion_Tipo, Detalle_Tipo, Estado)
        VALUES (6, 'Libre', 'Articulo libre de cotizacion, no vinculado al inventario', 'A');

        SET IDENTITY_INSERT dbo.Tipos_Cata OFF;

        COMMIT TRANSACTION;
        PRINT 'Tipos_Cata: tipo 6 Libre creado.';
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET IDENTITY_INSERT dbo.Tipos_Cata OFF;
        DECLARE @Error NVARCHAR(4000) = ERROR_MESSAGE();
        RAISERROR('Tipos_Cata: no se pudo crear el tipo 6. %s', 16, 1, @Error);
    END CATCH
END
ELSE
    PRINT 'Tipos_Cata: el tipo 6 Libre ya existia.';
GO

-- ============================================================
-- SECCION 2: dbo.Detalle_Cotizacion_Insert
-- Parte de UPDATE_Detalle_Cotizacion_Insert_Sucursal.sql (version vigente). Solo se agrega el bloque del tipo 6:
-- inserta en Detalle_Cotizacion con la descripcion escrita, ID_Equipo = 'LIBRE', sin tocar Equipos_Historico,
-- Accesorios_Historico ni inventario. Otros tipos desconocidos se siguen ignorando como hoy (el front puede mandar 0).
-- ============================================================
CREATE OR ALTER PROCEDURE [dbo].[Detalle_Cotizacion_Insert]
    @Numero_Factura int,
    @ID_Sucursal int,
    @ID_Equipo varchar(30),
    @Descripcion varchar(100),
    @ID_Tipo int,
    @ID_Garantia int,
    @ID_Tipo_Factura int,
    @ID_Vendedor int,
    @SubTotal money,
    @cantidad int = null,
    @precio money = null,
    @Descuento money = null,
    @Itbis money = null,
    @Total money = null,
    @Estado char(1),
    @Usuario varchar(50),
    @fecha_registro datetime = null
AS
BEGIN
    IF @fecha_registro IS NULL
    BEGIN
        SET @fecha_registro = DATEADD(hour, -4, GETDATE());
    END;

    DECLARE @literal char(1);
    DECLARE @numero_factura_literal varchar(20);

    SELECT TOP (1)
        @literal = c.Literal
    FROM dbo.Cotizacion AS c
    WHERE c.Numero_Factura = @Numero_Factura
      AND c.ID_Sucursal = @ID_Sucursal
      AND c.Estado = 'A'
      AND LTRIM(RTRIM(c.Usuario)) = LTRIM(RTRIM(@Usuario))
    ORDER BY c.Codigo DESC;

    IF @literal IS NULL
    BEGIN
        RAISERROR('No se encontró la cabecera activa de la cotización para la sucursal indicada.', 16, 1);
        RETURN;
    END;

    SET @numero_factura_literal = RTRIM(@literal) + CONVERT(varchar(10), @Numero_Factura);

    IF @ID_Tipo = 1
    BEGIN
        INSERT INTO dbo.Equipos_Historico
        (
            Imei, ID_Modelo, ID_Tecnologia, ID_Garantia, ID_Condicion,
            ID_Estado_Bloqueo, ID_Almacen, ID_Suplidor, Numero_de_Factura,
            Precio_Por_Mayor, Precio_Detalle, Costo_Equipo, Desbloqueado,
            Disponible, Nota_Adicional, Nota_Historico, Usuario, Fecha_registro,
            Numero_Invetario, Numero_Registro, Usuario_Historico, Fecha_registro_Historico
        )
        SELECT
            Imei, ID_Modelo, ID_Tecnologia, ID_Garantia, ID_Condicion,
            ID_Estado_Bloqueo, ID_Almacen, ID_Suplidor, Numero_de_Factura,
            Precio_Por_Mayor, Precio_Detalle, Costo_Equipo, Desbloqueado,
            Disponible, Nota_Adicional,
            'Cotización # ' + CONVERT(varchar(50), @Numero_Factura),
            Usuario, Fecha_registro, Numero_Invetario, Numero_Registro,
            @Usuario, @fecha_registro
        FROM dbo.Equipos WITH (NOLOCK)
        WHERE Imei = @ID_Equipo;

        INSERT INTO dbo.Detalle_Cotizacion
        (
            Numero_Factura, ID_Equipo, Descripcion, ID_Tipo, ID_Garantia,
            cantidad, precio, SubTotal, Descuento, literalF, Itbis, Total,
            Estado, Usuario, Fecha_registro
        )
        VALUES
        (
            @Numero_Factura, @ID_Equipo, @Descripcion, @ID_Tipo, @ID_Garantia,
            @cantidad, @precio, @SubTotal, @Descuento, @numero_factura_literal,
            @Itbis, @Total, @Estado, @Usuario, @fecha_registro
        );

        RETURN;
    END;

    IF @ID_Tipo = 2
    BEGIN
        INSERT INTO dbo.Accesorios_Historico
        (
            ID_Accesorio, Imei_Equipo, ID_Modelo, ID_Almacen, Numero_de_Factura,
            Descripcion_Accesorio, Cantidad, Can_Max, Can_Min, Precio_Por_Mayor,
            Precio_Detalle, Costo_Equipo, Disponible, Disponible_Detalle, Estado,
            Usuario, Fecha_registro, Numero_Invetario, Codigo_Barra,
            Estado_Historico, Usuario_Historico, Fecha_registro_Historico
        )
        SELECT
            ID_Accesorio, Imei_Equipo, ID_Modelo, ID_Almacen, Numero_de_Factura,
            Descripcion_Accesorio, Cantidad, Can_Max, Can_Min, Precio_Por_Mayor,
            Precio_Detalle, Costo_Equipo, Disponible, Disponible_Detalle, Estado,
            Usuario, Fecha_registro, Numero_Invetario, Codigo_Barra,
            'A', @Usuario, DATEADD(hour, -4, GETDATE())
        FROM dbo.Accesorios
        WHERE ID_Accesorio = @ID_Equipo;

        INSERT INTO dbo.Detalle_Cotizacion
        (
            Numero_Factura, ID_Equipo, Descripcion, ID_Tipo, ID_Garantia,
            cantidad, precio, SubTotal, Descuento, literalF, Itbis, Total,
            Estado, Usuario, Fecha_registro
        )
        VALUES
        (
            @Numero_Factura, @ID_Equipo, @Descripcion, @ID_Tipo, @ID_Garantia,
            @cantidad, @precio, @SubTotal, @Descuento, @numero_factura_literal,
            @Itbis, @Total, @Estado, @Usuario, @fecha_registro
        );
    END;

    -- Articulo libre: no existe en el inventario. Solo se guarda la linea de la cotizacion.
    IF @ID_Tipo = 6
    BEGIN
        IF LTRIM(RTRIM(ISNULL(@Descripcion, ''))) = ''
        BEGIN
            RAISERROR('El artículo libre necesita una descripción.', 16, 1);
            RETURN;
        END;

        INSERT INTO dbo.Detalle_Cotizacion
        (
            Numero_Factura, ID_Equipo, Descripcion, ID_Tipo, ID_Garantia,
            cantidad, precio, SubTotal, Descuento, literalF, Itbis, Total,
            Estado, Usuario, Fecha_registro
        )
        VALUES
        (
            @Numero_Factura, 'LIBRE', LTRIM(RTRIM(@Descripcion)), @ID_Tipo,
            COALESCE(NULLIF(@ID_Garantia, 0), 1),
            @cantidad, @precio, @SubTotal, @Descuento, @numero_factura_literal,
            @Itbis, @Total, @Estado, @Usuario, @fecha_registro
        );
    END;
END;
GO

SET NOEXEC OFF;
GO

-- ============================================================
-- SECCION V: verificaciones (COMENTADAS). Seleccionar y ejecutar en SSMS.
-- ============================================================
/*
-- V.1) Solo lectura: debe salir 1 fila 6 Libre y TieneLibre > 0.
SELECT DB_NAME() AS Base, ID_Tipo, Descripcion_Tipo, Detalle_Tipo, Estado FROM dbo.Tipos_Cata ORDER BY ID_Tipo;
SELECT CHARINDEX('IF @ID_Tipo = 6', OBJECT_DEFINITION(OBJECT_ID('dbo.Detalle_Cotizacion_Insert'))) AS TieneLibre;

-- V.2) SOLO EN LA BASE DE PRUEBAS. Prueba con ROLLBACK: no deja nada guardado.
--      Usa la ultima cotizacion activa como cabecera, agrega una linea libre y comprueba que
--      no cambian Equipos_Historico, Accesorios_Historico, Equipos ni Accesorios.
BEGIN TRANSACTION;

DECLARE @Num INT, @Suc INT, @Usu VARCHAR(50);
SELECT TOP (1) @Num = Numero_Factura, @Suc = ID_Sucursal, @Usu = LTRIM(RTRIM(Usuario))
FROM dbo.Cotizacion WHERE Estado = 'A' ORDER BY Codigo DESC;

DECLARE @EqH INT = (SELECT COUNT(*) FROM dbo.Equipos_Historico),
        @AcH INT = (SELECT COUNT(*) FROM dbo.Accesorios_Historico),
        @AcC INT = (SELECT SUM(Cantidad) FROM dbo.Accesorios),
        @EqD INT = (SELECT COUNT(*) FROM dbo.Equipos WHERE Disponible = 'S');

EXEC dbo.Detalle_Cotizacion_Insert
     @Numero_Factura = @Num, @ID_Sucursal = @Suc, @ID_Equipo = '0', @Descripcion = '  Funda de prueba libre  ',
     @ID_Tipo = 6, @ID_Garantia = 0, @ID_Tipo_Factura = 0, @ID_Vendedor = 0, @SubTotal = 500,
     @cantidad = 2, @precio = 250, @Descuento = 0, @Itbis = 90, @Total = 590, @Estado = 'A', @Usuario = @Usu;

SELECT TOP (3) Numero_Factura, ID_Equipo, Descripcion, ID_Tipo, ID_Garantia, cantidad, precio, Total, literalF
FROM dbo.Detalle_Cotizacion WHERE Numero_Factura = @Num ORDER BY Fecha_registro DESC;   -- debe salir la linea LIBRE

SELECT (SELECT COUNT(*) FROM dbo.Equipos_Historico) - @EqH AS Cambio_EquiposHist,         -- 0
       (SELECT COUNT(*) FROM dbo.Accesorios_Historico) - @AcH AS Cambio_AccesoriosHist,   -- 0
       (SELECT SUM(Cantidad) FROM dbo.Accesorios) - @AcC AS Cambio_Accesorios,            -- 0
       (SELECT COUNT(*) FROM dbo.Equipos WHERE Disponible = 'S') - @EqD AS Cambio_Equipos; -- 0

-- Descripcion vacia: debe dar el error "El articulo libre necesita una descripcion."
EXEC dbo.Detalle_Cotizacion_Insert
     @Numero_Factura = @Num, @ID_Sucursal = @Suc, @ID_Equipo = '0', @Descripcion = '   ',
     @ID_Tipo = 6, @ID_Garantia = 1, @ID_Tipo_Factura = 0, @ID_Vendedor = 0, @SubTotal = 0,
     @Estado = 'A', @Usuario = @Usu;

ROLLBACK TRANSACTION;
*/
