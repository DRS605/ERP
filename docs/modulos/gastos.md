# Módulo Gastos

Registro de **facturas de compra y gastos**, con sus líneas y sus impuestos. Cada una puede enlazarse a un **proveedor** (entidad del módulo Terceros): se guarda su id y una copia de su nombre. También admite proveedor como texto libre para altas rápidas.

## Modelo

`Gasto` { Serie/Numero (nº de registro), Fecha (registro), FechaFactura (expedición), FechaOperacion, ProveedorTexto,
Concepto, **Lineas[]**, **Desglose[]** (un impuesto por fila), BaseImponible, CuotaIva, CuotaRecargo, CuotaAutoliquidada,
NoDeducible, Suplidos, PorcentajeIrpf/RetencionIrpf, Total, Divisa/Cambio/TotalDivisa, Estado, NumeroFacturaProveedor,
ProveedorNif, ClaveRetencion, FormaPagoId, FechaVencimiento, Vencimientos[], NotasInternas }. Multiempresa (RLS).

### Líneas e impuestos (C4a)

- **Línea** (`LineaGasto`): artículo o descripción, cantidad, unidad, precio, dos descuentos, tipo de IVA, cuenta, centro de
  coste, porcentaje deducible y de qué albarán, pedido o concepto adicional viene. `Importe` fija lo que suma cuando no es la
  cantidad por el precio.
- **IVA de la línea** sin indicar: el de compra del artículo; sin artículo, el del proveedor o el general. Con un proveedor de
  régimen especial, el de su régimen.
- **Autoliquidación.** En las adquisiciones intracomunitarias (`INTRA`) y la inversión del sujeto pasivo (`ISP`) el proveedor no
  cobra IVA: la cuota la calcula la empresa al tipo del artículo, al del proveedor o al general (`PorcentajeAutoliquidado` lo
  cambia), se apunta a la vez en 472 y 477 y no entra en el total. En una intracomunitaria la línea dice además si es mercancía o
  un servicio (`Servicio`; sin indicar, según el artículo o la cuenta), que se declaran con distinta clave en el
  [modelo 349](modelo-349.md).
- **No deducible.** `PorcentajeDeducible` por línea (100 por defecto). Lo que no se deduce es más coste: va a la cuenta de la
  línea, al centro de coste y a los informes de beneficio. Una empresa en **recargo de equivalencia** no deduce nada y sus
  artículos llevan el recargo del tipo.
- **Suplidos.** Una línea `Suplido` no lleva IVA ni es gasto: suma al total y va a la cuenta indicada (555 por defecto).
- **Cuotas y total del documento.** `Cuotas` ajusta la cuota de un tipo a la que trae escrita la factura, hasta 1 €
  (`gasto.cuota_no_cuadra`). `TotalFactura`, si se indica, ha de coincidir (`gasto.total_no_cuadra`).
- **Divisa.** Las líneas van en la moneda de la factura y los importes contables en euros, al cambio acordado o al del día
  (`divisa.sin_tasa` si no hay). Sin indicarla, una factura con líneas toma la del proveedor.
- No se mezclan IVA e IGIC (`gasto.impuestos_mezclados`) ni hay bases negativas en un tipo (`gasto.base_negativa`).
- Un alta sin `Lineas` crea una sola con el concepto, la base y el IVA indicados.

### Registro, fechas y duplicados (C4a)

- **Nº de registro** correlativo por empresa, serie y año (`FC2026/00001`), distinto del nº del proveedor. La serie (documento
  `FacturaCompra`) se asigna por proveedor, centro o empresa. Solo se elimina la última registrada
  (`gasto.numero_intermedio`); las demás quedan anuladas con su número.
- **Fechas.** `Fecha` es la de registro: la contable y la de deducción del IVA. `FechaFactura` es la de expedición: de ella
  salen los vencimientos y la que declara el SII; no puede ser posterior a la de registro.
- **Duplicados.** El mismo nº del mismo proveedor (por ficha o por NIF, con o sin el prefijo ES) en el mismo año se rechaza:
  409 `gasto.factura_duplicada`, con el registro que ya lo tiene. Una anulada libera su número.
- **Periodo cerrado.** Con las facturas de compra cerradas hasta un día (Ajustes › Cierre de periodos) no se registra, anula ni
  cambia de fecha o proveedor nada de ese periodo (`gasto.periodo_bloqueado`); completar los demás datos sigue siendo posible.

### Factura de varios albaranes y pedidos (C4b)

- **De dónde vienen sus líneas.** Cada una puede venir de una línea de albarán, de una de pedido o de un concepto adicional de
  cualquiera de los dos, o ser suelta. Todos los documentos son del mismo proveedor (`gasto.varios_proveedores`) y, si se
  proponen juntos, de la misma moneda. El precio y el IVA son los de la factura, aunque no coincidan con los del albarán.
- **Cantidades.** Se puede facturar una parte; entre todas las facturas, no más de lo recibido o pedido
  (`gasto.cantidad_superada`). Lo recibido se factura desde su albarán antes que lo pendiente de recibir del pedido
  (`pedido.recibido_sin_facturar`). Lo recibido **sin precio** toma el de su factura (C4d): el
  albarán queda valorado con él, y lo conserva aunque la factura se anule. La línea propuesta lo indica (`sinPrecio`). «Facturar» en el pedido sí exige
  que el albarán esté valorado (`albaran.sin_valorar`).
- **Conceptos adicionales.** Los de importe fijo, con la primera factura; los demás, con la mercancía sobre la que se calculan.
- **Conceptos de otros documentos (C4d).** La factura de un transportista, una aseguradora o un agente liquida los conceptos adicionales que se le deben de ventas y compras
  ([detalle](conceptos-adicionales.md#liquidación-con-la-factura-del-acreedor-c4d)). `Liquida` en la línea: sin indicarlo al corregir, conserva los suyos; vacío, los quita.
- **Coste de la mercancía (C4d).** La factura corrige el coste de entrada de sus albaranes, y una línea suelta (arancel, descarga, transporte) se puede imputar al de los albaranes que
  se indiquen: `Imputa` con sus `Albaranes` (hasta 200) y su `Reparto` por importe, kilos, unidades o bultos
  ([detalle](compras.md#coste-de-entrada-y-facturas-c4d)). No se imputan las líneas que ya vienen de un documento, los suplidos ni las que liquidan conceptos
  (`gasto.imputacion_no_valida`); albarán ajeno o anulado, `gasto.imputacion_desconocida`; sin artículos, `gasto.imputacion_sin_articulos`; sin kilos o bultos en las fichas,
  `gasto.reparto_sin_datos`. Sin indicar `Imputa` al corregir, la línea conserva los suyos; sin albaranes, los quita.
- **Cabecera.** Forma de pago y centro de coste de los documentos cuando coinciden; si no, los del proveedor.
- **Asiento.** Lo contabilizado al recibir (4009) se salda entero con lo que se factura, también si la factura viene más barata, y
  sin que quede un céntimo al facturar por partes.

### Corrección, anulación y adjuntos (C4b)

- **Corregir** (`PUT /compras/facturas/{id}`) cambia cualquier dato de una factura registrada, líneas incluidas. Conserva su nº de
  registro; sus albaranes y pedidos quedan al día; el asiento anterior se deshace **en su misma fecha** y se hace el nuevo. Si el
  ejercicio de aquel ya está cerrado, el contraasiento va con fecha de hoy.
- **Lo que no admite**: importes, fecha o proveedor de un periodo cerrado (`gasto.periodo_bloqueado`; las notas y demás datos, sí);
  un total menor que lo pagado, ni otro proveedor o moneda, si tiene pagos (`gasto.con_pagos`); nº, proveedor y fecha de un recibo
  de compensación o autofactura expedidos (`gasto.documento_expedido_fijo`); la cantidad de lo que se facturó antes de recibirse, si
  ya se ha recibido (`gasto.mercancia_recibida`).
- **Aprobación.** Si al corregirla supera el límite, vuelve a quedar pendiente de aprobación y su asiento se deshace; si baja de él, la
  solicitud pendiente queda anulada. Rechazarla, anularla o eliminarla deja sus documentos por facturar.
- **Anular** pide el motivo y guarda quién y cuándo.
- **Adjuntos** (`adjunto_gasto`): el documento original y los que lo acompañan, en PDF, foto (JPEG, PNG o WebP) o XML, hasta 10 MB cada uno y 10 por
  factura. El tipo se comprueba por su contenido. Se admiten también en anuladas y de periodos cerrados.

### Facturas rectificativas del proveedor (C5a)

Una rectificativa se registra como una factura más, con `Rectifica`: el método, la causa, la clave de declaración y las facturas que corrige. Lleva su propio nº de registro en la
misma serie y cuenta en el periodo en que se registra (LIVA art. 114.Dos.2.º). La factura rectificada no se toca.

- **Por diferencias**: trae solo lo que cambia. Una devolución se escribe en negativo por la cantidad (−10 × 1,00) y una rebaja, por el precio (100 × −0,10). También puede sumar.
- **Por sustitución**: trae la factura entera como ha de quedar. Se guarda, se contabiliza y se paga la **diferencia** con la que sustituye (`Total`); lo que lleva escrito es `TotalDocumento`, y su
  desglose incluye las filas de la sustituida en negativo (`DeRectificada`).
- **Causa** (`CausaRectificacionCompra`). Propone la clave: `R4` en «Error en los datos de identificación» y «Otra causa», que pide su motivo; `R1` en las demás. Se puede cambiar.
- **Facturas rectificadas.** Hasta 100 del mismo proveedor (la ficha o, sin ella, su NIF) y la misma moneda, al cambio que tuvieron. Las que no están registradas se indican con su número y su fecha, solo por
  diferencias. Un descuento por volumen puede decir el periodo en lugar de las facturas (RD 1619/2012 art. 15.4).
- **Líneas.** `RectificaLineaId` dice qué línea corrige cada una: toma de ella el artículo, el impuesto, la cuenta y el centro de coste. No facturan albaranes ni pedidos, ni liquidan conceptos adicionales.
  Se avisa si se abona más de lo que se facturó.
- **Lo que no se admite**: corregir una que ya se ha sustituido (se rectifica la nueva) o sustituir una que ya tiene rectificativas por diferencias; pasar de factura a rectificativa. Una factura con
  rectificativas no se anula ni cambia sus importes, fechas, número o proveedor (`gasto.rectificada`): antes hay que anular la rectificativa.
- **Pago.** Lo abonado se descuenta en el momento de lo que falte por pagar en las facturas que corrige. Lo que sobra queda [a favor de la empresa](tesoreria.md#lo-que-debe-un-proveedor-c5a).
- **Contabilidad.** Cada línea resta en su cuenta. Un descuento posterior que no es de ninguna línea va a la 609. Al sustituir, solo se mueven las cuentas de lo que cambia.
- **Coste de la mercancía.** Las de precio, calidad, descuento posterior y error de IVA cambian el [coste de entrada](compras.md#coste-de-entrada-y-facturas-c4d); las de mercancía o envases devueltos,
  cantidad y operación sin efecto, no.
- **Impuestos.** 303, casillas 40 y 41 (y 14 y 15 lo que autoliquidó la empresa); 390, 639 y 62 (29 y 30). El 349 corrige el trimestre de la factura original. En el SII va con su tipo R1–R5, `S` con el importe
  rectificado o `I`, y las facturas rectificadas. El libro de recibidas dice a cuál rectifica.
- **Las que expide la empresa.** La de una autofactura o un recibo de compensación la emite también la empresa, con su propia serie (`AFR`) y su impreso, que cita la factura rectificada.

La rectificativa de una [devolución a proveedor](devoluciones-compra.md) se propone desde ella y queda enlazada línea a línea (`LineaDevolucionId`).

### Factura del proveedor

Un gasto es la factura que expidió el proveedor, así que guarda cómo la identificó él:

- **`NumeroFacturaProveedor`** (hasta 60): su nº de factura. Lo piden el libro de IVA soportado y
  el SII de recibidas (`NumSerieFacturaEmisor`). Error `gasto.numero_factura_largo` si se pasa.
- **`ProveedorNif`** (hasta 20): NIF del emisor, normalizado (mayúsculas, sin espacios, guiones ni
  puntos). Si el gasto va a un proveedor de ficha, **manda el de la ficha** (`NifFiscal`, o `NifIva`
  si no tiene); el que llega en la petición solo se usa para el proveedor de texto libre o una ficha
  sin NIF. Error `gasto.nif_largo`.
- **`ClaveRetencion`**: con retención, la clave con la que se declara (ver
  [modelos de retenciones](modelos-retenciones-irpf.md)); si no se indica, la de la ficha del
  proveedor y, si tampoco, **G01**. Sin retención no hay clave. Una clave que no existe da
  `retencion.clave_invalida` (400).

**IVA y retención de la ficha del proveedor (T5a).** Con un proveedor de ficha, lo que no se indica se
toma de su ficha:
- **`CodigoIva`** sin enviar: el que toca por su régimen de IVA (`IvaDeCompra`: su IVA por defecto en
  el régimen general; INTRA, NOSUJETO, IVA0, ISP o REAGP12 en los demás). Si la empresa no tiene un
  tipo activo de esa clase: `gasto.regimen_iva_sin_tipo` (400).
- **`PorcentajeIrpf`** sin enviar: su retención por defecto. Un `0` explícito es «sin retención».

Detalle en [Terceros · Proveedor: condiciones de compra y parte fiscal](terceros.md#proveedor-condiciones-de-compra-y-parte-fiscal-t5a).

Una factura con varios tipos de IVA es **un solo registro** con su desglose. Las registradas antes como un gasto por tipo se
conservan así, y el SII las agrupa por nº, NIF y fecha. El **concepto** ya no lleva el nº de la factura (la
recepción de facturas lo pone como «Factura de {proveedor}» y el pedido de compra como «Compra a
{proveedor}»); la **referencia contable** del documento pendiente es `Fra. {nº} · {concepto}`,
recortada a 80 caracteres para que un concepto largo no impida contabilizar el gasto.

Cálculo, por cada impuesto: `cuota = redondeo(base × IVA%)` y `recargo = redondeo(base × RE%)`; `retención = redondeo(base ×
IRPF%)`; `total = base + cuota + recargo + suplidos − retención` (sin la cuota autoliquidada).

## Recibo de compensación y autofactura (T7d3a)

A dos clases de proveedor no les factura el proveedor: **la empresa expide el documento** de la compra con su
propia serie y su número es el que identifica la compra en el libro de recibidas y en el SII.

| Proveedor | Documento | Serie por defecto | Base legal |
|---|---|---|---|
| Agricultor del **REAGP** (ficha con régimen `Agricultura`) | **Recibo de compensación** | `RC` (`TipoDocumento.ReciboCompensacion`) | LIVA art. 130 |
| Agricultor en **régimen general con acuerdo de autofacturación** vigente en la fecha de la compra | **Autofactura** («Facturación por el destinatario») | `AF` (`TipoDocumento.Autofactura`) | RD 1619/2012, art. 5 |

Lo decide `DocumentosDeCompra.Para(proveedor, fecha)`. La fecha del acuerdo llega en `ProveedorDto.AutofacturacionDesde`
desde el agricultor enlazado a la ficha (ver [Terceros · Agricultores](terceros.md#agricultores--socios-completado-en-t7d2)).

**Al registrar el gasto**
- No se indica nº de factura: lo pone la serie. Indicarlo da 400 `gasto.numero_documento_expedido`, con un mensaje que
  explica que el agricultor del REAGP no factura (o que hay acuerdo de autofacturación).
- El NIF y el domicilio (calle y población) del titular figuran en el documento: sin ellos, 400
  `gasto.documento_sin_nif` o `gasto.documento_sin_domicilio` («complétalo en su ficha»).
- El recibo solo admite un tipo de IVA de clase *compensación agraria* (`REAGP12`, `REAGP105`): con otro, 400
  `gasto.recibo_sin_compensacion`.
- El número sale de su [serie](numeracion-series.md) (la del proveedor, la del centro o la general; `RC` y `AF` de fábrica) y del año de la fecha de la compra: `RC2026/000001`.
  Se asigna al registrar, también si el gasto queda pendiente de aprobación; si luego se rechaza o se anula, el número
  queda en el gasto anulado. No se puede eliminar (409 `gasto.con_documento_expedido`): dejaría un hueco.
- **Lugar de la operación** (`LugarOperacion`, hasta 120 caracteres; `gasto.lugar_largo`): sin indicar, la población
  del titular.
- La referencia contable es `Recibo {nº} · {concepto}` o `Autofra. {nº} · {concepto}`.

**Lo que queda fijo**
- El nº (409 `gasto.numero_documento_expedido`), el proveedor y la fecha (409 `gasto.documento_expedido_fijo`): cambiarlos
  es expedir otro documento, así que se anula el gasto y se registra de nuevo. El concepto, el lugar y la forma de pago
  se siguen corrigiendo.
- Un gasto sin documento no se pasa a un proveedor o a una fecha que lo requieren (409 `gasto.requiere_documento`).

**Firma del titular o conformidad del proveedor** (`FirmadoEn`)
- La compensación solo se deduce con el **original firmado** por el titular (y pagado); la autofactura necesita la
  aceptación del proveedor. `POST /gastos/{id}/firma` con `{ "fecha": … }` (sin fecha, hoy) la anota; `DELETE` la quita.
- No anterior a la fecha del documento (`gasto.firma_anterior`), ni posterior a hoy (`gasto.firma_futura`), ni en un
  gasto anulado (409 `gasto.anulado`). Un gasto sin documento no tiene firma (409 `gasto.sin_documento`).

**Impreso** (`GET /gastos/{id}/pdf`, QuestPDF, `IGeneradorPdfDocumentoCompra`)
- Dos páginas: *original para la empresa adquirente* y *duplicado para el titular de la explotación* (recibo), o
  *ejemplar para el proveedor* y *ejemplar para el destinatario* (autofactura).
- **Recibo**: serie y número, fecha, empresa que lo expide, titular (nombre, NIF, domicilio y nº de socio si lo es),
  producto entregado, lugar y fecha de la entrega, precio, % e importe de la compensación, retención de IRPF con su
  clave, total a percibir, el texto legal y la firma del titular («Firmado el …» si consta).
- **Autofactura**: el proveedor como emisor, la mención «Facturación por el destinatario», destinatario, base, IVA,
  retención, total, lugar de la operación y la conformidad del proveedor («Aceptada el …»).
- Un gasto anulado se imprime con la marca **ANULADO**; uno sin documento da 409 `gasto.sin_documento`.

**Efectos fiscales (T7d3b).** La compensación del recibo no es IVA soportado: se deduce aparte (LIVA art. 130 y 134).

| Dónde | Qué hace |
|---|---|
| Modelo 303 | La compensación sale en la **casilla 42** («Compensaciones régimen especial A.G. y P.») y no en el IVA deducible. Se informa también la base de esas compras. Ver [informes](informes.md#resúmenes-fiscales-trimestrales-303-y-130). |
| Modelo 390 | **Casilla 60**: compras que originan compensaciones (la base). **Casilla 61**: compensaciones. |
| Libro de recibidas | Columna **Tipo de documento** (*Recibo REAGP*, *Autofactura*, *Factura*, *Sin factura*); en el recibo, **cuota de IVA 0** y el importe en **Compensación REAGP**, con el % de la compensación. |
| SII de recibidas | **TipoFactura F6**, clave de régimen **02** y, por cada tipo, `BaseImponible`, `PorcentCompensacionREAGYP` e `ImporteCompensacionREAGYP` (sin tipo ni cuota de IVA); `CuotaDeducible` = la compensación. |
| Modelos 111 y 190 | La retención va con la clave H de la ficha del agricultor (`H01` agrícola o ganadera por defecto). La base de retención es el precio, sin la compensación. |

Qué compra es una compensación: la que lleva un **recibo de compensación** o, en las de antes del recibo, la de un tipo de
IVA del catálogo de clase *compensación agraria* (`REAGP12`, `REAGP105` o uno propio de esa clase, activo o no). Lo decide
`Informes.Aplicacion.CompensacionesReagp` con el puerto `IConsultaUsoIva.CodigosAsync`.

## Vencimientos (T6c2a)

Un gasto se paga en uno o varios **plazos** (`VencimientoGasto`: número, fecha e importe; tabla
`vencimiento_gasto`, *owned* del gasto). La suma de los plazos es el total y `FechaVencimiento` es la
del último. Antes un gasto no guardaba ni su forma de pago ni cuándo vencía: la previsión lo ponía en
su fecha.

**De dónde salen.** Igual que en la factura de venta, con el mismo resolvedor
(`PlazosPago.Resolver`, en Organización):

| Paso | Qué decide |
| --- | --- |
| 1. Forma de pago | La indicada en el gasto; si no, la de las **condiciones del proveedor en la empresa**; si no, su **habitual** (`FormaPagoDefectoId`). Se guarda en `FormaPagoId`. |
| 2. Días y plazos | Los de la forma (días hasta el primero, nº de plazos y días entre plazos). Sin forma, los **días hasta el vencimiento** de las condiciones; sin nada, al contado. |
| 3. Días de pago del mes | Los de las condiciones (hasta tres) mandan sobre el día fijo de la forma. Cada plazo pasa al siguiente día de pago. |

- Una forma **al contado** no se aplaza ni se mueve.
- Una forma **«ya pagada»** (pago automático) vence al contado: el pago se registra en el acto.
- Sin proveedor ni forma: un único vencimiento en la fecha del gasto.
- Una forma indicada que no existe: `forma_pago.no_encontrada` (**404**).
- El gasto pendiente de aprobación ya lleva sus plazos; cuentan cuando se aprueba.

**Al modificar** (`PUT /gastos/{id}`, parcial) se puede cambiar `formaPagoId`. Los plazos se recalculan
solo si cambia la **fecha**, el **proveedor** o la **forma**: editar el concepto o el nº de factura no los
mueve, aunque las condiciones del proveedor hayan cambiado desde entonces. Si el gasto pasa a otro
proveedor y no se elige otra forma, se toma la de ese proveedor.

**Lo pagado.** Los pagos se siguen registrando contra el gasto entero (Tesorería). Lo pagado salda
primero los plazos que vencen antes (`GastoDto.PendientePorVencimiento`). Lo usan la cartera de pago, la
previsión de tesorería y las pantallas de pagos.

**En otra moneda (C4d).** Una factura en divisa se paga en ella, con los euros que han salido del banco y su diferencia de cambio; ver
[Pagos en otra moneda](tesoreria.md#pagos-en-otra-moneda-c4d). Una anulada o pendiente de aprobación no admite pagos (409 `gasto.no_pagable`).

**Compatibilidad.** La migración `VencimientosGasto` pone a los gastos ya registrados un plazo único por
el total en su fecha (como los trataba la previsión) y `fecha_vencimiento = fecha`.

## Pago y contabilización con las condiciones del proveedor (T6c2b)

- **Cómo se le paga.** Las transferencias SEPA y el confirming pagan el gasto a la cuenta que fijan las
  condiciones del proveedor en la empresa (o a su predeterminada para pagos) y solo desde su banco propio
  si tiene uno fijado. Un gasto **anulado** o **pendiente de aprobación** no entra en ninguna remesa de
  pago, y tampoco el de un proveedor con los pagos bloqueados. La lista de lo que se puede pagar es
  `GET /tesoreria/pagos/pendientes`; ver [Ficheros bancarios](ficheros-bancarios.md).
- **Con qué cuenta se asienta.** El gasto lleva al pendiente de contabilizar la **cuenta de gasto** de
  las condiciones del proveedor (también cuando se aprueba más tarde), que va por delante de las reglas y
  por detrás de las cuentas del artículo o la familia que se compra, y se da de alta en el plan si hace
  falta. El reparto por artículos se guarda en `reparto_contable` para usarlo al aprobarlo; ver
  [Contabilidad · Cuenta de gasto del proveedor](contabilidad.md#cuenta-de-gasto-del-proveedor-t6c2b).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/gastos` | permiso `gasto.leer` | Lista de gastos. |
| `GET` | `/gastos/buscar` | permiso `gasto.leer` | Búsqueda paginada: `texto` (concepto, proveedor, nº de factura o NIF), `estado`, `desde`/`hasta`, `importeMin`/`importeMax`, `proveedorId`, `pagina`, `tamanoPagina`. |
| `GET` | `/gastos/{id}` | permiso `gasto.leer` | Obtiene un gasto. |
| `POST` | `/gastos` | permiso `gasto.gestionar` | Registra una factura de compra: con `Lineas`, o con `BaseImponible` y `CodigoIva` si es de una sola. **201** |
| `PUT` | `/gastos/{id}` | permiso `gasto.gestionar` | Modifica datos **no contables** (concepto, fecha, proveedor, nº y NIF de la factura, clave de retención, forma de pago). **Parcial**: lo que no se envía se conserva. Los importes no se editan. Recalcula los plazos si cambian la fecha, el proveedor o la forma. |
| `POST` | `/gastos/{id}/anular` | permiso `gasto.gestionar` | Anula el gasto y **revierte su contabilización**. **409** si tiene pagos. |
| `DELETE` | `/gastos/{id}` | permiso `gasto.gestionar` | Elimina un gasto anulado o pendiente de aprobación (sin pagos). **204** |
| `GET` | `/compras/facturas` | permiso `gasto.leer` | Lista: `desde`, `hasta`, `proveedorId`, `situacion` (`PendienteAprobacion`, `PorPagar`, `Vencida`, `Pagada`, `AFavor`, `Anulada`), `documento`, `sinFirmar`, `sinAdjunto`, `rectificativas` y `texto` (nº, nº del proveedor, proveedor, NIF, concepto, líneas y albaranes). Hasta 1.000, con `hayMas`. |
| `GET` | `/compras/facturas/nueva` | permiso `gasto.leer` | Con lo que empieza una factura del proveedor `proveedorId` en `fecha`: condiciones, albaranes y pedidos por facturar, y conceptos adicionales pendientes de otros documentos. |
| `POST` | `/compras/facturas/lineas` | permiso `gasto.leer` | Las líneas que salen de los `Albaranes`, `Pedidos` o `Lineas` indicados, con sus conceptos adicionales, forma de pago y centro de coste, y las que liquidan los `Conceptos` de otros documentos del acreedor `ProveedorId` (`Agrupar`: una por concepto). |
| `POST` | `/compras/facturas/calcular` | permiso `gasto.leer` | La `Factura` calculada sin registrarla, con sus avisos (total que no cuadra, duplicada, periodo cerrado). `FacturaId` si es la corrección de una. |
| `POST` | `/compras/facturas` | permiso `gasto.gestionar` | La registra; es la misma operación que `POST /gastos`. **201** |
| `GET` | `/compras/facturas/{id}` | permiso `gasto.leer` | La factura, su forma de pago, sus albaranes, sus pedidos, sus adjuntos y las rectificativas que la corrigen. |
| `PUT` | `/compras/facturas/{id}` | permiso `gasto.gestionar` | La corrige entera, importes incluidos. |
| `POST` | `/compras/facturas/{id}/anular` | permiso `gasto.gestionar` | La anula con su `Motivo` (obligatorio). |
| `GET` | `/compras/facturas/{id}/pagos` | permiso `gasto.leer` | Pagado y pendiente, por vencimiento, y los pagos hechos. |
| `GET` | `/compras/facturas/{id}/compensables` | permiso `gasto.leer` | Con qué facturas del proveedor se puede saldar: las pendientes si está a favor, o las que están a favor si falta por pagar. |
| `POST` | `/compras/facturas/{id}/compensar` | permiso `pago.registrar` | Descuenta entre ella y otras `Facturas` (`FacturaId`, `Importe`). **204** |
| `POST` | `/compras/facturas/{id}/reembolso` | permiso `pago.registrar` | El proveedor devuelve lo que hay a favor en ella, entero o en parte. **204** |
| `GET` | `/compras/facturas/{id}/asiento` | permiso `gasto.leer` | Su asiento vigente, o por qué no lo tiene. |
| `POST` `GET` `DELETE` | `/compras/facturas/{id}/adjuntos[/{adjuntoId}]` | permiso `gasto.gestionar` (ver: `gasto.leer`) | Añade (`Nombre`, `Contenido` en base64), descarga y quita documentos adjuntos. |
| `GET` | `/gastos/{id}/pdf` | permiso `gasto.leer` | Recibo de compensación o autofactura (original y duplicado). **409** `gasto.sin_documento` si no tiene. |
| `POST` | `/gastos/{id}/firma` | permiso `gasto.gestionar` | Anota la firma del titular (o la conformidad del proveedor) con `{ "fecha": … }`; sin fecha, hoy. |
| `DELETE` | `/gastos/{id}/firma` | permiso `gasto.gestionar` | Quita la firma anotada por error. |

### Ciclo de vida y reversión contable

- **Modificar** (`PUT /gastos/{id}`) solo cambia datos sin efecto contable; los importes se corrigen en
  `PUT /compras/facturas/{id}`, que rehace el asiento.
- **Anular** marca el gasto `Anulado` y, a través del puerto de núcleo `IReversionContable` (lo
  implementa Contabilidad), revierte su contabilización: si el documento solo estaba pendiente lo
  cancela, y si ya tenía asiento le genera un **contrasiento** (mismos apuntes con el debe y el haber
  invertidos, cuadra por construcción). En modo Simple (sin asientos) no hay nada que revertir. Se
  bloquea si el gasto tiene pagos registrados (puerto `IConsultaPagosDocumento`, lo implementa
  Tesorería): hay que reversar los pagos antes. Si el gasto venía de facturar un **pedido de compra**,
  la anulación libera el pedido: lo facturado vuelve a estar pendiente de facturar. Gastos llama a cada
  `IOrigenGasto` registrado; Compras lo implementa.
- **Eliminar** solo borra gastos ya anulados o pendientes de aprobación (nunca uno registrado) y sin
  pagos.
- **Qué computa.** Solo el gasto **registrado** cuenta en impuestos, libros e informes
  (`EstadosGasto.Computa`). El anulado no existe a efectos fiscales; el pendiente de aprobación aún no
  se ha aceptado (ni se contabiliza ni se paga).

## Persistencia

Esquema **`gastos`**, tabla `gasto` (RLS por empresa) con `forma_pago_id`, `fecha_vencimiento` y, desde la migración
`DocumentoExpedidoEnGasto` (T7d3a), `documento_expedido` (`ReciboCompensacion`/`Autofactura`), `lugar_operacion` y
`firmado_en`, y
tablas `vencimiento_gasto` y, desde `FacturaDeCompraConLineas` (C4a), `linea_gasto` (`gasto_id` con borrado en cascada e
índice). Esa migración da a cada gasto anterior su línea y su nº de registro, por orden de fecha dentro de cada año. `CorreccionYAdjuntosDeFactura`
(C4b) añade quién, cuándo y por qué se anuló, y la tabla `adjunto_gasto` (RLS). `RectificativasRecibidas` (C5a) añade `rectificacion` (jsonb) y, en cada línea, la factura y la línea que corrige. Repositorio con escritura
(`IRepositorioGastos`) y consultas (`IConsultaGastos`), que usan Tesorería e Informes. Las vistas
(`GastoDto`) llevan `formaPagoId`, `fechaVencimiento` y `vencimientos`.

## Tests

- **Factura con líneas (C4a)**: `FacturaCompraLineasTests` (varios tipos, autoliquidación, no deducible, recargo, suplidos,
  ajuste de cuotas, divisa, vencimientos y numeración), `ComprasMultiIvaTests` en Informes y, de integración,
  `FacturaCompraLineasEndpointsTests` (asiento, libro, 303 y SII, moneda, duplicados, numeración, cierre de periodo y empresa en
  recargo de equivalencia).
- **Varios albaranes, corrección y adjuntos (C4b)**: `FacturaDeAlbaranesEndpointsTests` (factura conjunta y su anulación, por partes,
  lo que se rechaza, corrección con su asiento, mercancía recibida después, aprobación, conceptos adicionales, adjuntos, lista por
  situación y aislamiento por empresa); `LiquidacionConceptosEndpointsTests` (la factura del acreedor de principio a fin, agrupada, en otra moneda y lo que se rechaza),
  `PagosDivisaEndpointsTests` y `CosteDeEntradaEndpointsTests` ([coste de entrada](compras.md#coste-de-entrada-y-facturas-c4d)); unitarios `FicheroRecibidoTests`, `SituacionFacturaCompraTests`, los de `AlbaranCompraTests` y los de
  `ReversionDocumento` en su fecha.
- **Rectificativas (C5a)**: `RectificacionCompraTests`, los de rectificativas de `AjustesDeCosteTests`, `ComprasMultiIvaTests` y `Modelo349Tests`; integración `RectificativasCompraEndpointsTests` (10: por
  diferencias, por sustitución, saldo a favor, coste, lo que se rechaza, descuento por volumen, otra moneda, autofactura e intracomunitaria); React `rectificativas-compra.test.tsx`.
- **Unitarios**: cálculo de IVA soportado y retención, validaciones, anulación; modificación de datos
  no contables (y guarda de que no se modifica un anulado); contrasiento con debe/haber invertidos
  (en Contabilidad). `GastoFacturaProveedorTests`: nº y NIF normalizados, longitudes, clave G01 por
  defecto, sin retención no hay clave, clave inexistente rechazada, referencia contable.
- **Integración**: registrar/listar/obtener y aislamiento por empresa; ciclo modificar → anular →
  eliminar; no se anula un gasto con pagos (**409**); no se elimina un registrado (**409**).
  `FacturaProveedorEnGastoTests`: el NIF de la ficha manda; el PUT parcial conserva nº, NIF y
  proveedor; nº demasiado largo → 400; recepción, pedido de compra e importación llevan el nº al
  gasto; un concepto de 160 caracteres llega a la cola de contabilización.

- **Recibo de compensación y autofactura (T7d3a)**: unitarios `GastoDocumentoExpedidoTests` (21: expedir una sola vez,
  nº, proveedor y fecha fijos, firma entre la fecha del documento y hoy, anulado, qué documento toca y qué necesita) y
  dos de `ProveedorDeAgricultorTests` (domicilio tomado del agricultor); integración `DocumentosCompraEndpointsTests` (9:
  numeración RC y serie asignada, validaciones, autofactura desde la fecha del acuerdo, bloqueos de la edición, firma,
  búsqueda por documento y pendientes, PDF, aislamiento por empresa); React `documentos-compra.test.tsx`.
- **Vencimientos (T6c2a)**: `GastoVencimientosTests` (9: plazos que suman el total, días de pago,
  contado, regenerar, reparto de lo pagado, vista sin plazos) y `PlazosPagoTests` en Organización (8);
  integración `VencimientosGastoTests` (10: forma habitual, condiciones de la empresa, días sin forma,
  contado, forma inexistente, «ya pagada», modificar fecha/forma/concepto, cambio de proveedor, cartera
  de pago y previsión).

- **Pantallas (C4c)**: React `facturas-compra.test.tsx` (24): lista y filtros, alta desde albaranes y pedidos, recuperación de líneas,
  contabilización por línea, cuotas y total, vencimientos, adjuntos, corrección, anulación, pagos, recibos y autofacturas, y solo lectura.

## Interfaz

### Facturas de compra (React, C4c)

`/facturas-compra` sustituye a la pantalla «Gastos», cuya dirección (`/gastos`) sigue abriéndola.

- **Lista.** Fecha, registro, nº de factura, proveedor, concepto, situación, vencimiento, adjuntos, total y pendiente. Se filtra en el
  servidor por texto, situación, documento (facturas, recibos, autofacturas, sin firmar o sin adjunto) y fechas.
- **Nueva factura** (`/facturas-compra/nuevo`). Se elige el proveedor (de ficha, o un nombre y un NIF) o se llega con él y sus líneas desde
  «Facturar» de un pedido (`?pedidos=`) o de uno o varios albaranes (`?albaranes=`), o desde «Conceptos por acreedor» (`?conceptos=`). Pestañas:
  - **Factura**: cabecera, líneas, impuestos y totales. «Recuperar pendiente» enseña lo que el proveedor tiene por facturar: albaranes y pedidos con
    sus conceptos adicionales, y los de otras compras y ventas que cobra él; lo que va en otra moneda no se puede marcar, y lo recibido sin precio queda a falta de escribirlo.
    Cada línea tiene su contabilización: cuenta, centro de coste, cuota deducible, suplido e imputación al coste de albaranes. Las cuotas se ajustan a las del papel del proveedor, y vuelven a las calculadas al cambiar las
    líneas; «Total de la factura» se contrasta al registrar.
  - **Vencimientos**: los de la forma de pago, o los que se escriban, que han de sumar el total.
  - **Documentos**: los ficheros se eligen aquí y se suben al registrar. **Notas**: las internas.
- **Ficha** (`/facturas-compra/{id}`). Lo mismo para corregirla, con sus pagos y «Registrar pago», su asiento vigente, sus albaranes y pedidos, y
  «Anular» con su motivo. De un recibo o una autofactura se imprime el documento y se anota la firma o la conformidad; su número, fecha y
  líneas no cambian. Anulada, o sin permiso para gestionarla, se ve sin campos.
- **Rectificativas (C5a).** «Registrar rectificativa» en la ficha, o «Factura rectificativa» como tipo de documento en una nueva. Tiene su causa, método, clave y motivo, y las facturas que corrige, elegidas entre las
  del proveedor o escritas. «Líneas de la factura rectificada» enseña las de esas facturas, con lo que queda por abonar de cada una: se escribe la cantidad abonada o el precio correcto, o un descuento para todas. Con
  «Error en el IVA aplicado» se abona la línea y se vuelve a poner para cambiarle el impuesto; por sustitución se copian enteras. En la ficha se ve qué rectifica o por cuál está rectificada, y en «Vencimientos y
  pagos» se descuenta de otra factura o se registra el reembolso.
- **Importaciones (C6a).** Las declaraciones aduaneras (DUA) se registran con las facturas de compra y tienen su propia pantalla: [importaciones](importaciones.md).
- **Enlaces.** Desde el pedido, el albarán, la ficha del agricultor y los pagos se abre la factura.

### Interfaz clásica (Gastos)

Alta y edición del gasto con **Nº de la factura del proveedor**, **NIF del proveedor** (bloqueado si
lo da la ficha) y **Clave de retención** (si hay IRPF). Al elegir un proveedor de ficha se precargan
su NIF, su IRPF y su clave. La lista enseña «Fra. {nº}» bajo el concepto y el NIF bajo el proveedor,
y se puede buscar por ambos.

**Recibo de compensación y autofactura (T7d3a).**
- **Clásica (Gastos).** Filtro por documento, referencia y marca de firma en la lista, botones Imprimir y Firma; el alta
  oculta el nº y pide el lugar cuando toca; «Editar gasto» enseña el bloque del documento (imprimir, anotar y quitar la
  firma) y bloquea nº, fecha y proveedor.
- **Ficha del agricultor.** Pestaña **Recibos** (REAGP) o **Compras** (régimen general) con lo que se le ha comprado.

**Forma de pago y vencimientos (T6c2a).**
- **Clásica.** Columna «Vence» en Gastos y en Pagos (en Pagos, el primer plazo pendiente, en rojo si ha
  vencido, ordenado por él); «Editar gasto» enseña los plazos y cambia la forma de pago.
