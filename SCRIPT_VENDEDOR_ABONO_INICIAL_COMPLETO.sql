-- =====================================================================
-- UTILIDADES POR VENDEDOR + TIPO DE PAGO DEL ABONO INICIAL - SCRIPT COMPLETO
-- Idempotente: se puede correr mas de una vez.
-- Requiere SCRIPT_RETENCION_TARJETA_COMPLETO.sql ya aplicado.
-- Primero en MV_SYSTEM. Al desplegar: principal y espejo de cada empresa.
-- Se puede ejecutar antes de publicar el API y el front (todo es opcional / NULL por defecto).
-- =====================================================================


-- #####################################################################
-- 1. Utilidades: filtro por vendedor
-- #####################################################################
-- ============================================================
-- Utilidades: filtro por vendedor
-- Agrega @Vendedor int = null como ultimo parametro de:
--   * Ver_Utilidades_Precio_Detalle
--   * Ver_Utilidades_Abonos_Credito_Detalle
-- Filtro: (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor) en todos los bloques que filtran por sucursal sobre ft.
-- Los abonos de credito cuentan para el vendedor de la factura. Con @Vendedor NULL el resultado es identico al actual.
-- Requiere: CREATE_RETENCION (seccion 2 de SCRIPT_RETENCION_TARJETA_COMPLETO.sql).
-- Idempotente (CREATE OR ALTER). Ejecutar primero en MV_SYSTEM; al desplegar, en la base principal y en el espejo.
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
	select * from
(
    --Ganancia en Equipo
    select
        coalesce(sum(coalesce(df.costo_equipo, 0)), 0) as Costo_Equipos,
        coalesce(sum(df.total), 0) as Venta_Equipos,
        coalesce(sum(coalesce(df.Itbis, 0)), 0) as Itbis_Equipos,
        coalesce(sum(df.total - coalesce(df.costo_equipo, 0) - coalesce(df.Itbis, 0)), 0) as Ganancia_Equipos
    from  Detalle_Facturas df
    inner join dbo.Facturas ft on ft.Numero_Factura = df.Numero_Factura
                              and df.literalF = ft.literal + convert(varchar(10), ft.Numero_Factura)
    where
        ft.estado = 'A'
        and ft.ID_Sucursal = coalesce(@Sucursal, ft.ID_Sucursal)
        and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		and ft.ID_Tipo_Pagos <> 2
		and df.id_tipo in (1)
		and ft.ID_Tipo_Factura <> 3
        and ft.Fecha_registro >= convert(date, @Fecha_Inicio) and ft.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
        and df.Estado = 'A'

) as EQUIPOS
	, (
		--Ganancia en Accesorio
		select coalesce(sum(coalesce(ac.costo_equipo, 0) * df.cantidad), 0)                                         as Costo_Accesorios
			 , coalesce(sum(df.total), 0)                                                                            as Venta_Accesorios
			 , coalesce(sum(coalesce(df.Itbis, 0)), 0)                                                               as Itbis_Accesorios
			 , coalesce(sum(df.total - (coalesce(ac.costo_equipo, 0) * df.cantidad) - coalesce(df.Itbis, 0)), 0)     as Ganancia_Accesorios
		  from Detalle_Facturas df
		 inner join dbo.Facturas ft on ft.Numero_Factura = df.Numero_Factura
		 inner join Accesorios ac on df.id_equipo = ac.id_accesorio
		 where df.estado = 'A'
		     and ft.ID_Sucursal = coalesce(@Sucursal, ft.ID_Sucursal)
		   and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		   and ft.ID_Tipo_Pagos <> 2
		   and df.id_tipo = 2
		   and ft.ID_Tipo_Factura <> 3
		   and df.literalF = ft.literal + convert(varchar(10), ft.numero_factura)
		   and ft.Fecha_registro >= convert(date, @Fecha_Inicio) and ft.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
		   and df.Estado = 'A'
		   and ft.Estado = 'A') as ACCESORIOS
	, (
		--Ganancia en reparaciones (una reparacion por linea: por ID_Reparacion o por Imei)
		select coalesce(sum(coalesce(rp.Costo, 0) * coalesce(df.cantidad, 1)), 0)                                              as Costo_Reparaciones
			 , coalesce(sum(df.Total), 0)                                                                                      as Venta_Reparaciones
			 , coalesce(sum(coalesce(df.Itbis, 0)), 0)                                                                         as Itbis_Reparaciones
			 , coalesce(sum(df.Total - coalesce(rp.Costo, 0) * coalesce(df.cantidad, 1) - coalesce(df.Itbis, 0)), 0)           as Ganancia_Reparaciones
		  from Detalle_Facturas df
		 inner join dbo.Facturas ft on ft.Numero_Factura = df.Numero_Factura and df.literalF = ft.literal + convert(varchar(10), ft.Numero_Factura)
		 cross apply (select top (1) r.Costo
		                from dbo.Reparaciones r
		               where r.Numero_Factura = ft.Numero_Factura
		                 and r.Estado = 'A'
		                 and (df.ID_Equipo = convert(varchar(30), r.ID_Reparacion) or df.ID_Equipo = convert(varchar(30), r.Imei))
		               order by case when df.ID_Equipo = convert(varchar(30), r.ID_Reparacion) then 0 else 1 end, r.ID_Reparacion) rp
		 where df.Estado = 'A'
		   and ft.Estado = 'A'
		   and ft.ID_Sucursal = coalesce(@Sucursal, ft.ID_Sucursal)
		   and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		   and ft.ID_Tipo_Pagos <> 2
		   and df.ID_Tipo in (3, 4)
		   and ft.ID_Tipo_Factura = 4
		   and ft.Fecha_registro >= convert(date, @Fecha_Inicio) and ft.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))) as REPARACIONES
	, (
		--Ganancia en desbloqueo (logica sin cambios; pendiente de revisar)
		select coalesce(sum(d.SubTotal * df.cantidad), 0)                       as Costo_Desbloqueos
			 , coalesce(sum(df.total), 0)                                       as Venta_Desbloqueos
			 , coalesce(sum(df.Itbis), 0)                                       as Itbis_Desbloqueos
			 , coalesce(sum(df.total - (d.SubTotal * df.cantidad) - df.Itbis), 0) as Ganancia_Desbloqueos
		  from Detalle_Facturas df
		 inner join dbo.Facturas ft on ft.Numero_Factura = df.Numero_Factura
		 inner join dbo.Desbloqueos d on df.id_equipo = d.ID_Desbloqueos and d.numero_factura = ft.numero_factura
		 where df.estado = 'A'
		     and ft.ID_Sucursal = coalesce(@Sucursal, ft.ID_Sucursal)
		   and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		   and ft.ID_Tipo_Pagos <> 2
		   and df.id_tipo = 5
		   and ft.ID_Tipo_Factura <> 3
		   and df.literalF = ft.literal + convert(varchar(10), ft.numero_factura)
		   and ft.Fecha_registro >= convert(date, @Fecha_Inicio) and ft.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
		   and df.Estado = 'A' And d.Estado = 'A') as DESBLOQUEOS
	, (
		-- Abonos recibidos durante el período en facturas a crédito.
		-- Se presentan por separado; no se suman las ventas completas ni se atribuyen a una categoría.
		-- Con vendedor: cuentan para el vendedor de la factura.
		select coalesce(sum(try_convert(decimal(18, 2), hp.Total_Abono)), 0) as Abonos_Credito
		  from dbo.Historio_Pagos hp
		 inner join dbo.Facturas ft
		    on ft.Numero_Factura = try_convert(int, hp.Numero_factura)
		   and ft.ID_Sucursal = hp.Id_Sucursal
		   and ft.ID_Cliente = hp.id_Cliente_Suplidor
		 where ft.Estado = 'A'
		   and ft.ID_Tipo_Pagos = 2
		   and ft.ID_Tipo_Factura <> 3
		   and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		   --and hp.Tipo_Factura = 1
		   and hp.Id_Sucursal = coalesce(@Sucursal, hp.Id_Sucursal)
		   and hp.Total_Abono > 0
		   and hp.Fecha_registro >= convert(date, @Fecha_Inicio) and hp.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
	) as ABONOS_CREDITO
	, (
		-- Retencion de tarjeta de las facturas de venta del periodo (a nivel de factura, sin prorrateo)
		select coalesce(sum(ft.Monto_Retencion_Tarjeta), 0) as Retencion_Tarjeta
		  from dbo.Facturas ft
		 where ft.Estado = 'A'
		   and ft.ID_Sucursal = coalesce(@Sucursal, ft.ID_Sucursal)
		   and (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
		   and ft.ID_Tipo_Pagos <> 2
		   and ft.ID_Tipo_Factura <> 3
		   and ft.Fecha_registro >= convert(date, @Fecha_Inicio) and ft.Fecha_registro < dateadd(day, 1, convert(date, @Fecha_Final))
	) as RETENCION
end
GO

-- Restaura la ejecucion normal (si la comprobacion previa la desactivo, la seccion siguiente corre igual).
SET NOEXEC OFF;
GO

-- ============================================================
-- Ver_Utilidades_Abonos_Credito_Detalle: RetencionAbono, RetencionFactura y filtro por vendedor
-- ============================================================
CREATE OR ALTER PROCEDURE dbo.Ver_Utilidades_Abonos_Credito_Detalle
    @Sucursal INT = NULL,
    @Fecha_Inicio DATETIME,
    @Fecha_Final DATETIME,
    @Vendedor INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        hp.Id,
        hp.id_Cliente_Suplidor AS IdCliente,
        COALESCE(
            NULLIF(LTRIM(RTRIM(CONCAT(COALESCE(co.Nombres, ''), ' ', COALESCE(co.Apellidos, '')))), ''),
            CONCAT('Cliente #', hp.id_Cliente_Suplidor)
        ) AS Cliente,
        ft.Numero_Factura AS NumeroFactura,
        hp.Fecha_registro AS FechaAbono,
        TRY_CONVERT(DECIMAL(18, 2), hp.Total_Abono) AS MontoAbono,
        CONVERT(DECIMAL(18, 2), hp.Monto_Retencion_Tarjeta) AS RetencionAbono,
        -- Abono que salda: retencion de todos los abonos activos de la factura hasta este (no es ganancia)
        CONVERT(DECIMAL(18, 2), CASE WHEN hp.Pendiente <= 0 THEN retFactura.Retencion ELSE 0 END) AS RetencionFactura,
        CASE WHEN COALESCE(saldoActual.Pendiente, hp.Pendiente, 0) <= 0 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS FacturaSaldada,
        CASE WHEN hp.Pendiente <= 0 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS EsAbonoQueSaldaFactura,
        costo.CostoFactura,
        CONVERT(DECIMAL(18, 2), ft.Total) AS TotalFactura,
        CONVERT(DECIMAL(18, 2), CASE
            WHEN hp.Pendiente <= 0 THEN ft.Total - ft.Itbis - costo.CostoFactura
            ELSE 0
        END) AS GananciaAbono,
        hp.Usuario,
        hp.Nota
    FROM dbo.Historio_Pagos hp
    INNER JOIN dbo.Facturas ft
        ON ft.Numero_Factura = TRY_CONVERT(INT, hp.Numero_factura)
       AND ft.ID_Sucursal = hp.Id_Sucursal
       AND ft.ID_Cliente = hp.id_Cliente_Suplidor
    LEFT JOIN dbo.Clientes cl
        ON cl.ID_Cliente = ft.ID_Cliente
    LEFT JOIN dbo.Contactos co
        ON co.ID_Contacto = cl.ID_Contacto
    OUTER APPLY (
        SELECT COALESCE(SUM(COALESCE(df.Costo_Equipo, 0)), 0) AS CostoFactura
        FROM dbo.Detalle_Facturas df
        WHERE df.Numero_Factura = ft.Numero_Factura
          AND df.LiteralF = ft.literal + CONVERT(VARCHAR(10), ft.Numero_Factura)
          AND df.Estado = 'A'
    ) costo
        OUTER APPLY (
                SELECT TOP (1) hpActual.Pendiente
                FROM dbo.Historio_Pagos hpActual
                WHERE TRY_CONVERT(INT, hpActual.Numero_factura) = ft.Numero_Factura
                    AND hpActual.Id_Sucursal = ft.ID_Sucursal
                    AND hpActual.id_Cliente_Suplidor = ft.ID_Cliente
                    AND hpActual.Estado = 'A'
                ORDER BY hpActual.Fecha_registro DESC, hpActual.Id DESC
        ) saldoActual
    OUTER APPLY (
        SELECT COALESCE(SUM(COALESCE(hpR.Monto_Retencion_Tarjeta, 0)), 0) AS Retencion
        FROM dbo.Historio_Pagos hpR
        WHERE TRY_CONVERT(INT, hpR.Numero_factura) = ft.Numero_Factura
          AND hpR.Id_Sucursal = ft.ID_Sucursal
          AND hpR.id_Cliente_Suplidor = ft.ID_Cliente
          AND hpR.Estado = 'A'
          AND hpR.Id <= hp.Id
    ) retFactura
    WHERE ft.Estado = 'A'
      AND ft.ID_Tipo_Pagos = 2
      AND ft.ID_Tipo_Factura <> 3
      AND (@Vendedor IS NULL OR ft.ID_Vendedor = @Vendedor)
      AND hp.Id_Sucursal = COALESCE(@Sucursal, hp.Id_Sucursal)
      AND hp.Total_Abono > 0
      AND hp.Fecha_registro >= CONVERT(DATE, @Fecha_Inicio)
      AND hp.Fecha_registro < DATEADD(DAY, 1, CONVERT(DATE, @Fecha_Final))
    ORDER BY hp.Fecha_registro DESC, hp.Id DESC;
END;
GO


-- #####################################################################
-- 2. Tipo de pago del abono inicial en prefacturas a credito
-- #####################################################################
-- =====================================================================
-- ABONO INICIAL DE FACTURAS A CREDITO CON TIPO DE PAGO (PREFACTURAS)
--
-- Que hace:
--   1. Agrega PreFacturas.ID_Tipo_Pagos_Abono (INT NULL): tipo de pago del abono inicial.
--   2. PreFacturas_Insert: parametro opcional @ID_Tipo_Pagos_Abono (se guarda en la columna nueva).
--   3. Procesar_PreFactura: si la prefactura es a credito (2), tiene abono > 0 y tipo de pago
--      del abono (distinto de 2 y 6), registra en Historio_Pagos la fila del abono inicial con
--      ese tipo de pago y calcula la retencion de tarjeta del abono. Facturas.Abono ya se copia
--      en el INSERT de la factura (no se suma de nuevo). Prefacturas sin tipo (anteriores)
--      se comportan igual que hoy.
--
-- Idempotente: se puede correr mas de una vez (COL_LENGTH y CREATE OR ALTER).
-- Requisito: la seccion 2 de SCRIPT_RETENCION_TARJETA_COMPLETO.sql
--            (dbo.Abono_Calcular_Retencion_Tarjeta) ya debe existir.
-- Orden: ejecutar primero en MV_SYSTEM; al desplegar, en la base principal y en el espejo.
-- Se puede ejecutar antes de publicar el API y el front.
-- =====================================================================

IF COL_LENGTH('dbo.PreFacturas', 'ID_Tipo_Pagos_Abono') IS NULL
    ALTER TABLE dbo.PreFacturas ADD ID_Tipo_Pagos_Abono INT NULL;
GO

CREATE OR ALTER PROCEDURE [dbo].[PreFacturas_Insert]
@Numero_PreFactura INT OUTPUT,
@ID_Cliente INT,
@ID_Tipo_Factura INT,
@ID_Vendedor INT = NULL,
@ID_Tipo_Pagos INT = NULL,
@ID_Sucursal INT,
@SubTotal MONEY = NULL,
@Descuento MONEY = NULL,
@Itbis MONEY = NULL,
@NFCTipoNumero VARCHAR(50) = NULL,
@NFCFISCAL VARCHAR(50) = NULL,
@NCF_NUMERO VARCHAR(50) = NULL,
@RNC VARCHAR(11) = NULL,
@Abono MONEY = NULL,
@Tiempo_Credito DATETIME = NULL,
@Total MONEY = NULL,
@Cantidad_Articulos INT,
@Nota VARCHAR(500) = NULL,
@Estado CHAR(1) = 'P',
@Usuario VARCHAR(50),
@Fecha_Registro DATETIME = NULL,
@Fecha_Procesamiento DATETIME = NULL,
@Usuario_Procesamiento VARCHAR(50) = NULL,
@Literal CHAR(1) = 'X',
@Cotizacion_Numero INT = 0,
@ID_Garantia INT = NULL,
@ID_Tipo_Pagos_Abono INT = NULL
AS
BEGIN
    IF @Numero_PreFactura IS NULL
    BEGIN
        SET @Numero_PreFactura = ISNULL((SELECT MAX(Numero_PreFactura) FROM PreFacturas), 0) + 1
    END

    IF @Fecha_Registro IS NULL
    BEGIN
        SET @Fecha_Registro = dateadd (hour,-4,getdate())
    END

	 set @Literal = (select literal from Almacen_Cata where ID_Almacen = (select ID_Almacen from sucursales_cata where ID_Sucursal = @ID_Sucursal))

  Set @Numero_PreFactura = (Select IsNull(Max(Numero_PreFactura),1)
                              From PreFacturas
                              Where Literal = @Literal)

  Set @Numero_PreFactura = @Numero_PreFactura+1 -- Incrementa la Factura

    INSERT INTO PreFacturas (
        Numero_PreFactura, ID_Cliente, ID_Tipo_Factura, ID_Vendedor, ID_Tipo_Pagos, ID_Sucursal,
        SubTotal, Descuento, Itbis, NFCTipoNumero, NFCFISCAL, NCF_NUMERO, RNC, Abono, Tiempo_Credito, Total,
        Cantidad_Articulos, Nota, Estado, Usuario, Fecha_Registro, Fecha_Procesamiento, Usuario_Procesamiento, Literal, Cotizacion_Numero,
        ID_Garantia, ID_Tipo_Pagos_Abono
    )
    VALUES (
        @Numero_PreFactura, @ID_Cliente, @ID_Tipo_Factura, @ID_Vendedor, @ID_Tipo_Pagos, @ID_Sucursal,
        @SubTotal, @Descuento, @Itbis, @NFCTipoNumero, @NFCFISCAL, @NCF_NUMERO, @RNC, @Abono, @Tiempo_Credito, @Total,
        @Cantidad_Articulos, @Nota, @Estado, @Usuario, @Fecha_Registro, @Fecha_Procesamiento, @Usuario_Procesamiento, @Literal, @Cotizacion_Numero,
        @ID_Garantia, @ID_Tipo_Pagos_Abono
    )

    -- Retornar el registro recién insertado
    SELECT TOP 1 *
    FROM PreFacturas
    WHERE Numero_PreFactura = @Numero_PreFactura
    ORDER BY Fecha_Registro DESC
END
GO

CREATE OR ALTER PROCEDURE [dbo].[Procesar_PreFactura]
    @Numero_PreFactura INT,
    @Usuario_Procesamiento VARCHAR(50),
    @Nuevo_Numero_Factura INT OUTPUT,
    @Mensaje NVARCHAR(200) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @RowsAffected INT = 0;
    DECLARE @TipoPago INT;
    DECLARE @AbonoPF MONEY;
    DECLARE @TipoPagoAbono INT;
    DECLARE @LoteAbono UNIQUEIDENTIFIER;

    BEGIN TRY
        BEGIN TRANSACTION;

        SELECT @TipoPago = ID_Tipo_Pagos,
               @AbonoPF = Abono,
               @TipoPagoAbono = ID_Tipo_Pagos_Abono
        FROM PreFacturas
        WHERE Numero_PreFactura = @Numero_PreFactura
          AND Estado = 'P';

        IF @TipoPago IS NULL
        BEGIN
            SET @Nuevo_Numero_Factura = 0;
            SET @Mensaje = 'PreFactura no encontrada o no esta en estado Pendiente (P)';
            ROLLBACK TRANSACTION;
            SELECT @Nuevo_Numero_Factura AS Cod_Factura, @Mensaje AS Mensaje;
            RETURN;
        END;

        SELECT @Nuevo_Numero_Factura =
            ISNULL(MAX(Numero_Factura), 0) + 1
        FROM Facturas;

        INSERT INTO Facturas
        (
            Numero_Factura, ID_Cliente, ID_Tipo_Factura, ID_Vendedor,
            ID_Tipo_Pagos, ID_Sucursal, SubTotal, Descuento, Itbis,
            NFCTipoNumero, RNC, Abono, Tiempo_Credito, Total,
            Cantidad_Articulos, Nota, Estado, Usuario, Fecha_Registro,
            Literal, Cotizacion_Numero, ID_Garantia
        )
        SELECT
            @Nuevo_Numero_Factura,
            ID_Cliente,
            ID_Tipo_Factura,
            ID_Vendedor,
            ID_Tipo_Pagos,
            ID_Sucursal,
            SubTotal,
            Descuento,
            Itbis,
            NFCTipoNumero,
            RNC,
            Abono,
            Tiempo_Credito,
            Total,
            Cantidad_Articulos,
            Nota,
            'A',
            @Usuario_Procesamiento,
            DATEADD(HOUR, -4, GETDATE()),
            Literal,
            Cotizacion_Numero,
            -- Garantia: la de la prefactura; si no la tiene (prefacturas anteriores), la de sus lineas; si no, 7 = No Aplica
            COALESCE(ID_Garantia,
                     (SELECT MAX(d.ID_Garantia) FROM PreDetalle_Facturas d
                       WHERE d.Numero_PreFactura = @Numero_PreFactura AND d.Estado = 'P'),
                     7)
        FROM PreFacturas
        WHERE Numero_PreFactura = @Numero_PreFactura
          AND Estado = 'P';

        SET @RowsAffected = @@ROWCOUNT;

        IF @RowsAffected = 0
        BEGIN
            SET @Nuevo_Numero_Factura = 0;
            SET @Mensaje = 'Error: No se pudo insertar la cabecera de la factura';
            ROLLBACK TRANSACTION;
            SELECT @Nuevo_Numero_Factura AS Cod_Factura, @Mensaje AS Mensaje;
            RETURN;
        END;

        INSERT INTO Detalle_Facturas
        (
            Numero_Factura, ID_Equipo, Descripcion, ID_Tipo,
            ID_Garantia, cantidad, precio, SubTotal, Descuento,
            LiteralF, Itbis, Total, Estado, Usuario,
            Fecha_registro, Costo_Equipo
        )
        SELECT
            @Nuevo_Numero_Factura,
            pf.ID_Equipo,
            pf.Descripcion,
            pf.ID_Tipo,
            pf.ID_Garantia,
            pf.cantidad,
            pf.precio,
            pf.SubTotal,
            pf.Descuento,
            CONCAT(p.Literal, @Nuevo_Numero_Factura),
            pf.Itbis,
            pf.Total,
            'A',
            @Usuario_Procesamiento,
            DATEADD(HOUR, -4, GETDATE()),
            pf.Costo_Equipo
        FROM PreDetalle_Facturas pf
        INNER JOIN PreFacturas p
            ON pf.Numero_PreFactura = p.Numero_PreFactura
        WHERE p.Numero_PreFactura = @Numero_PreFactura
          AND pf.Estado = 'P';

        SET @RowsAffected = @@ROWCOUNT;

        IF @RowsAffected = 0
        BEGIN
            SET @Nuevo_Numero_Factura = 0;
            SET @Mensaje = 'Error: No se encontraron detalles para procesar';
            ROLLBACK TRANSACTION;
            SELECT @Nuevo_Numero_Factura AS Cod_Factura, @Mensaje AS Mensaje;
            RETURN;
        END;

        -- Copiar pagos mixtos P -> F sin modificar la prefactura
        IF @TipoPago = 6
        BEGIN
            IF NOT EXISTS
            (
                SELECT 1
                FROM DetallesPagos_Factura
                WHERE Numero_Factura = @Numero_PreFactura
                  AND Tipo_Documento = 'P'
                  AND Estado = 'A'
            )
            BEGIN
                SET @Nuevo_Numero_Factura = 0;
                SET @Mensaje = 'Error: La prefactura Mixta no tiene detalles de pago';
                ROLLBACK TRANSACTION;
                SELECT @Nuevo_Numero_Factura AS Cod_Factura, @Mensaje AS Mensaje;
                RETURN;
            END;

            EXEC dbo.CopiarDetallesPagoPrefacturaAFactura
                @Numero_PreFactura = @Numero_PreFactura,
                @Numero_Factura = @Nuevo_Numero_Factura;
        END;

        -- Retencion de tarjeta: % y monto de la factura recien creada (ya tiene sus pagos)
        DECLARE @SucursalFactura INT =
            (SELECT TOP (1) ID_Sucursal FROM Facturas WHERE Numero_Factura = @Nuevo_Numero_Factura);

        EXEC dbo.Factura_Calcular_Retencion_Tarjeta
            @Numero_Factura = @Nuevo_Numero_Factura,
            @ID_Sucursal = @SucursalFactura;

        INSERT INTO Equipos_Historico
        (
            Imei, ID_Modelo, ID_Tecnologia, ID_Garantia,
            ID_Condicion, ID_Estado_Bloqueo, ID_Almacen,
            ID_Suplidor, Numero_de_Factura, Precio_Por_Mayor,
            Precio_Detalle, Costo_Equipo, Desbloqueado,
            Disponible, Nota_Adicional, Nota_Historico,
            Usuario, Fecha_registro, Numero_Invetario,
            Numero_Registro, Usuario_Historico,
            Fecha_registro_Historico
        )
        SELECT
            Imei,
            ID_Modelo,
            ID_Tecnologia,
            ID_Garantia,
            ID_Condicion,
            ID_Estado_Bloqueo,
            ID_Almacen,
            ID_Suplidor,
            Numero_de_Factura,
            Precio_Por_Mayor,
            Precio_Detalle,
            Costo_Equipo,
            Desbloqueado,
            Disponible,
            Nota_Adicional,
            'Vendido en factura #' + CONVERT(VARCHAR(50), @Nuevo_Numero_Factura),
            Usuario,
            Fecha_registro,
            Numero_Invetario,
            Numero_Registro,
            @Usuario_Procesamiento,
            DATEADD(HOUR, -4, GETDATE())
        FROM Equipos WITH (NOLOCK)
        WHERE Imei IN
        (
            SELECT DISTINCT ID_Equipo
            FROM PreDetalle_Facturas
            WHERE Numero_PreFactura = @Numero_PreFactura
              AND ID_Tipo = 1
              AND Estado = 'P'
        );

        UPDATE Equipos
        SET Disponible = 'N',
            Nota_Adicional = 'Vendido en factura #' +
                CONVERT(VARCHAR(50), @Nuevo_Numero_Factura),
            Numero_de_Factura = @Nuevo_Numero_Factura
        WHERE Imei IN
        (
            SELECT DISTINCT ID_Equipo
            FROM PreDetalle_Facturas
            WHERE Numero_PreFactura = @Numero_PreFactura
              AND ID_Tipo = 1
              AND Estado = 'P'
        );

        UPDATE a
        SET a.Cantidad = a.Cantidad - pf.cantidad
        FROM Accesorios a
        INNER JOIN PreDetalle_Facturas pf
            ON a.ID_Accesorio = pf.ID_Equipo
        WHERE pf.Numero_PreFactura = @Numero_PreFactura
          AND pf.ID_Tipo = 2
          AND pf.Estado = 'P';

        UPDATE Reparaciones
        SET ID_Estado_Taller = 3,
            SubTotal = pf.SubTotal,
            Descuento = pf.Descuento,
            Itbis = pf.Itbis,
            Numero_Factura = @Nuevo_Numero_Factura
        FROM PreDetalle_Facturas pf
        WHERE CONVERT(INT, pf.ID_Equipo) = Reparaciones.ID_Reparacion
          AND pf.Numero_PreFactura = @Numero_PreFactura
          AND pf.ID_Tipo IN (3, 4)
          AND pf.Estado = 'P';

        UPDATE PreFacturas
        SET Estado = 'C',
            Fecha_Procesamiento = DATEADD(HOUR, -4, GETDATE()),
            Usuario_Procesamiento = @Usuario_Procesamiento
        WHERE Numero_PreFactura = @Numero_PreFactura
          AND Estado = 'P';

        SET @RowsAffected = @@ROWCOUNT;

        IF @RowsAffected = 0
        BEGIN
            SET @Nuevo_Numero_Factura = 0;
            SET @Mensaje = 'Error: No se pudo actualizar el estado de la PreFactura';
            ROLLBACK TRANSACTION;
            SELECT @Nuevo_Numero_Factura AS Cod_Factura, @Mensaje AS Mensaje;
            RETURN;
        END;

        -- El detalle de la prefactura tambien pasa a 'C'
        UPDATE PreDetalle_Facturas
           SET Estado = 'C'
         WHERE Numero_PreFactura = @Numero_PreFactura
           AND Estado = 'P';

        -- Abono inicial a credito: se registra en el historial de pagos con su tipo de pago
        -- (Facturas.Abono ya lo copio el INSERT de la factura, no se suma de nuevo).
        -- Prefacturas sin tipo de pago del abono (anteriores) se comportan como antes.
        IF @TipoPago = 2
           AND ISNULL(@AbonoPF, 0) > 0
           AND @TipoPagoAbono IS NOT NULL
           AND @TipoPagoAbono NOT IN (2, 6)
        BEGIN
            SET @LoteAbono = NEWID();

            INSERT INTO dbo.Historio_Pagos
            (
                id_Cliente_Suplidor, Numero_factura, Id_Sucursal,
                Total_Factura, Total_Abono, Pendiente, Tipo_Factura,
                Usuario, Fecha_registro, ID_Tipo_Pagos, Nota, Id_Lote_Abono
            )
            SELECT
                f.ID_Cliente,
                f.Numero_Factura,
                f.ID_Sucursal,
                f.Total,
                f.Abono,
                f.Total - f.Abono,
                f.ID_Tipo_Factura,
                @Usuario_Procesamiento,
                DATEADD(HOUR, -4, GETDATE()),
                @TipoPagoAbono,
                'Abono inicial (prefactura #' + CONVERT(VARCHAR(50), @Numero_PreFactura) + ')',
                @LoteAbono
            FROM Facturas f
            WHERE f.Numero_Factura = @Nuevo_Numero_Factura;

            EXEC dbo.Abono_Calcular_Retencion_Tarjeta @IdLoteAbono = @LoteAbono;
        END;

        COMMIT TRANSACTION;

        SET @Mensaje =
            'Factura creada satisfactoriamente. Factura #' +
            CONVERT(VARCHAR(50), @Nuevo_Numero_Factura);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;

        SET @Nuevo_Numero_Factura = 0;
        SET @Mensaje = 'ERROR: ' + ERROR_MESSAGE();
    END CATCH;

    SELECT
        @Nuevo_Numero_Factura AS Cod_Factura,
        @Mensaje AS Mensaje;
END;
GO

-- #####################################################################
-- 3. Caja: la lista de prefacturas devuelve el abono y su tipo de pago
-- #####################################################################
-- PreFacturas_Consultar agrega Abono, ID_Tipo_Pagos_Abono y Tipo_Pago_Abono al final del SELECT.
-- Filtros y orden sin cambios. Requiere la columna PreFacturas.ID_Tipo_Pagos_Abono (seccion 2).
CREATE OR ALTER PROCEDURE [dbo].[PreFacturas_Consultar]
  @Estado CHAR(1) = NULL,         -- Opcional: filtrar por estado ('P', 'C', 'X') P= pendientes; C= cerradas; X= anuladas
  @ID_Sucursal INT = NULL,        -- Opcional: filtrar por sucursal
  @ID_Cliente INT = NULL,         -- Opcional: filtrar por cliente
  @Criterio VARCHAR(100) = NULL   -- Opcional: buscar por nombre o telefono
AS
BEGIN
    SELECT
        pf.Numero_PreFactura,
        pf.ID_Cliente,
        c.Nombres,
        c.Apellidos,
        t.Numero_Telefono,
        pf.ID_Tipo_Factura,
        tf.Descripcion_Factura_Tipo AS Tipo_Factura,
        pf.ID_Vendedor,
        ISNULL(cv.Nombres, '') AS Vendedor_Nombres,
        pf.ID_Tipo_Pagos,
        tp.Descripcion_Tipo_Pagos AS Tipo_Pago,
        pf.ID_Sucursal,
        sc.Sucursal_Descripcion AS Sucursal,
        pf.SubTotal,
        pf.Descuento,
        pf.Itbis,
        pf.Total,
        pf.Cantidad_Articulos,
        pf.Nota,
        pf.Estado,
        pf.Usuario,
        pf.Fecha_Registro,
        pf.Fecha_Procesamiento,
        pf.Usuario_Procesamiento,
        pf.Motivo_Anulacion,
        pf.NFCTipoNumero,
        pf.NFCFISCAL,
        pf.NCF_NUMERO,
        pf.RNC,
        pf.Cotizacion_Numero,
        pf.Literal,
        pf.Abono,
        pf.ID_Tipo_Pagos_Abono,
        tpa.Descripcion_Tipo_Pagos AS Tipo_Pago_Abono
    FROM PreFacturas pf
    INNER JOIN Clientes cl ON pf.ID_Cliente = cl.ID_Cliente
    INNER JOIN Contactos c ON cl.ID_Contacto = c.ID_Contacto
    LEFT JOIN Telefonos t ON t.ID_Contacto = c.ID_Contacto
    INNER JOIN Tipos_Facturas_Cata tf ON pf.ID_Tipo_Factura = tf.ID_Tipo_Factura
    LEFT JOIN Vendedores v ON v.ID_Vendedor = pf.ID_Vendedor
    LEFT JOIN Contactos cv ON v.ID_Contacto = cv.ID_Contacto
    LEFT JOIN Tipos_Pagos_Cata tp ON pf.ID_Tipo_Pagos = tp.ID_Tipo_Pagos
    LEFT JOIN Tipos_Pagos_Cata tpa ON pf.ID_Tipo_Pagos_Abono = tpa.ID_Tipo_Pagos
    LEFT JOIN Sucursales_cata sc ON pf.ID_Sucursal = sc.id_sucursal
    WHERE (@Estado IS NULL OR pf.Estado = @Estado)
      AND (@ID_Sucursal IS NULL OR pf.ID_Sucursal = @ID_Sucursal)
      AND (@ID_Cliente IS NULL OR pf.ID_Cliente = @ID_Cliente)
      AND (
            @Criterio IS NULL
            OR c.Nombres LIKE '%' + @Criterio + '%'
            OR c.Apellidos LIKE '%' + @Criterio + '%'
            OR c.Nombres + ' '+ c.Apellidos LIKE '%' + @Criterio + '%'
            OR t.Numero_Telefono LIKE '%' + @Criterio + '%'
          )
    ORDER BY pf.Fecha_Registro DESC
END
GO
