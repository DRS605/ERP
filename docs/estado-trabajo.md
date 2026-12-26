# Estado de trabajo — Core Evolution

> Nota de continuidad. Si se pierde el hilo de la conversación, **leer este fichero
> primero**. Refleja dónde estamos, qué está hecho y qué sigue. El trabajo real vive
> en git (commits pusheados) y en los ficheros del repo, no en el chat.

Rama de desarrollo: `claude/alxor-core-erp-mnggwz` · Autor: D. Ramírez

## Bloque 0 de la auditoría frente a Hispatec (rama `claude/sleepy-pasteur-oiizp8`)

La matriz de carencias está en `DRS605/Clon`, `docs/auditoria/MATRIZ_CARENCIAS_GESTION.md`
(revisión 2, criterio de producto). El Bloque 0 son 17 errores que corrompen datos o incumplen la
ley; se cierran uno a uno, cada uno con su test de regresión y su commit.

- **B0-1 · Editar no borra datos.** Los PUT de cliente, proveedor, agricultor, artículo, familia,
  forma de pago, tipo de IVA y tipo impositivo solo cambian lo que traen (`ActualizacionParcial`,
  ver §13 de `diseno-tecnico-funcional.md`). La consulta de familia devuelve ya sus cuentas, IVA,
  proveedor habitual y margen. UI clásica: el tipo impositivo ya no envía `centroId: null` y la
  cantidad mínima por proveedor se conserva. Tests: `EdicionSinPerdidaDeDatosTests` (19) y
  `ActualizacionParcialContratoTests` (13).
- **B0-2 · Factura impresa legal (RD 1619/2012).** El PDF A4 lleva el domicilio del destinatario
  (calle, CP, población, provincia y país si no es España), la fecha de la operación cuando difiere de
  la de expedición, la columna de descuento si alguna línea lo tiene y el cuadro de base y cuota por
  tipo de IVA y de recargo. La rectificativa se titula «FACTURA RECTIFICATIVA» e identifica la factura
  que rectifica (número y fecha), el motivo y la modalidad (por sustitución). Una factura anulada se
  marca como tal. Los PDF ya no usan ligaduras tipográficas: el texto copiado o leído del PDF sale
  entero. `FacturaDto` expone `RectificaNumero` y `RectificaFecha`. El detalle React muestra
  domicilio, fecha de operación, factura rectificada, motivo, descuento y recargo. Lógica pura en
  `Facturacion/Aplicacion/ContenidoLegalFactura.cs`. Tests: `ContenidoLegalFacturaTests` (18),
  `FacturaImpresaLegalTests` (8, leen el texto del PDF con PdfPig) y un test React.
  Pendiente para el módulo de Ventas: el bloque `Corrective` de Facturae en las rectificativas (necesita
  el código de motivo R1–R5) y exigir el domicilio del destinatario al emitir una factura completa.
- **B0-3 · Recargo de equivalencia en el asiento y lote tolerante.** El recargo viaja en
  `DocumentoContabilizable.CuotaRecargo` (factura y ticket) y se asienta en la `4771`; antes el asiento
  descuadraba y la factura nunca se contabilizaba. `POST /contabilidad/pendientes/contabilizar` ya no
  se para en el primer fallo: contabiliza lo que puede y devuelve los `errores` con su motivo, que
  queda en `documento_pendiente.ultimo_error` (también si falla la automática). La clásica lo muestra.
  Migración `RecargoYErrorEnPendientes` con reparación de las ventas con recargo ya encoladas (la repite
  `RellenoRecargoTodasLasEmpresas`: con la RLS forzada y un propietario que no sea superusuario, la
  primera no veía ninguna fila). Tests:
  `DocumentoPendienteTests` (+5) y `ContabilizacionRecargoYLoteTests` (5). Pendiente para Compras: el
  recargo soportado (hoy las compras no tienen recargo).
- **B0-4 · Gastos anulados fuera de los impuestos.** Un único criterio, `EstadosGasto.Computa`
  (solo el gasto registrado), aplicado en 303/130, 390/347, 349, 111/190, libro de IVA soportado, SII
  de recibidas, beneficio, panel, cartera, informes de compras y analítico por centro. Antes el gasto
  anulado (y el pendiente de aprobación) deducía IVA, salía en el 347 y se enviaba al SII. El libro de
  IVA repercutido excluye también las facturas anuladas y las rectificadas, y cuadra con el 303; el
  panel no suma facturas anuladas. Tests: `GastosNoComputablesTests` (6), `EstadosGastoTests` (5) y
  uno más en `ResumenesFiscalesTests`.
- **B0-5 · UI clásica: cada botón llama a su función.** Había cuatro funciones globales repetidas y la
  segunda anulaba a la primera: «PDF» del pedido y del albarán de venta pedían
  `/facturas//pedidos-venta/…`, «+ Nueva solicitud» de compras abría la de aprobación, la regla de
  contabilización abría la de aprobación y el «Cuadro» del inmovilizado pedía el de un préstamo.
  Ahora son `abrirPdfRuta`/`abrirPdfFactura`, `modalSolicitudCompra`/`modalSolicitudAprobacion`,
  `modalReglaContable`/`modalReglaAprobacion` y `verCuadroInmovilizado`/`verCuadroFinanciacion`. El PDF
  muestra el mensaje del servidor si falla. También fallaban con un apóstrofo en los datos el «Cuadro»
  de un préstamo, «Borrar» de un campo personalizado y «Editar» de una regla de contabilización.
  Tests: `frontend/src/clasica/interfazClasica.test.ts` (13), con un banco que carga el `index.html`
  real; 10 fallan con el código anterior.
- **B0-6 · SII de recibidas con la factura real y claves de retención.** El gasto guarda el nº de la
  factura del proveedor y su NIF (el de la ficha manda; normalizado) y la clave de retención. El SII
  de recibidas declaraba un nº inventado (`G{año}-{n}`) y el NIF vacío: ahora usa los reales, agrupa
  en un registro los gastos de una misma factura (un `DetalleIVA` por tipo), identifica con `IDOtro`
  al proveedor extranjero y, si a algún gasto del mes le falta el nº o el NIF, responde 400 con la
  lista a completar. El libro de IVA soportado enseña nº y NIF. Todas las retenciones se declaraban
  con clave G: ahora cada gasto lleva la suya (`G01`…`H04` al 111/190 con su subclave; `ARR` al
  **nuevo modelo 115**), heredada de la ficha del proveedor. Recepción, pedido de compra (que pide
  además la fecha de la factura) e importación de facturas llevan el nº al gasto; el concepto ya no
  lo incluye. `PUT /gastos/{id}` pasa a parcial. Arreglado de paso: un concepto de más de 80
  caracteres impedía encolar el gasto para contabilizar. `GET /impuestos/claves-retencion`. UI
  clásica y React (gastos, proveedor, facturar pedido, Informes); en la clásica, el IVA del resumen
  y de la lista de gastos ya no resta la retención. Migraciones `ClaveRetencionProveedor` y
  `FacturaProveedorEnGasto` (rellena la clave G01, el NIF de la ficha y el nº de la factura recibida,
  de todas las empresas aunque el propietario no sea superusuario: `RlsSql.ConTodasLasEmpresas`).
  Tests: `SiiRecibidasTests` (13), `GastoFacturaProveedorTests` (8), `ClaveRetencionTests` (7),
  `RetencionesIrpfTests` (+5), `DocumentoPendienteTests` (+1), `FacturaProveedorEnGastoTests` (15),
  `RellenoMigracionConRlsTests` (1), React `factura-proveedor.test.tsx` (6) y clásica
  `facturaProveedor.test.ts` (5).
  Pendiente: el modelo 180 (pide datos del inmueble), la fecha de registro contable propia en el SII,
  el NIF del emisor en la validación de una factura recibida de proveedor sin ficha (hoy se completa
  en el gasto) y, para Impuestos, la prorrata en la cuota deducible.
- **B0-7 · Recargo de equivalencia desde la ficha del cliente.** El recargo lo fija la ficha
  (`Cliente.RecargoEquivalencia`); el comando de emisión solo puede añadirlo. Antes se perdía al
  facturar un pedido, un presupuesto, una recurrente, un proyecto, un ticket o una rectificativa, que
  no lo pasaban. Ahora lo heredan todos: `EmitirFactura` usa `comando || ficha`, el ticket con cliente
  toma el de su ficha y la rectificativa el de la original o, si no lo llevaba, el de la ficha. Además
  se aplica línea a línea solo a entregas de bienes con IVA (art. 156 LIVA): ni artículos de tipo
  servicio, ni líneas libres marcadas `Servicio` (la mano de obra al facturar un proyecto), ni líneas
  sin cuota (exentas, ISP, no sujetas). Los cargos de documento (portes) lo llevan. `GET /impuestos`
  publica el % de recargo de cada tipo. UI: la ficha React de cliente expone el campo (y la lista lo
  marca); la factura, React y clásica, marca y bloquea la casilla si el cliente está en el régimen,
  deja marcarla a mano si no, y el total en vivo suma el recargo. Tests: `RecargoEquivalenciaLineasTests`
  (6), `RecargoEquivalenciaFichaClienteTests` (13), React `recargo-equivalencia.test.tsx` (6) y clásica
  `recargoEquivalencia.test.ts` (3).
  Corrección: la ficha clásica de artículo no ofrecía el tipo y guardaba todo como «Servicio», que ya
  no lleva recargo. Ahora muestra el tipo (propone «Bien»), la importación CSV toma «Bien» por defecto
  y la migración `ArticulosFisicosComoBien` reclasifica los artículos con rasgos de mercancía (stock,
  lote, peso, Intrastat, código de barras o movimientos). Tests: `ArticulosFisicosComoBienTests` (1),
  `ImportacionCsvEndpointsTests` (+1) y clásica (+2). Los artículos sin esos rasgos guardados desde la
  clásica siguen como servicio: conviene revisarlos.
  Pendiente para Ventas: presupuesto, pedido y albarán no calculan el recargo en sus totales (la
  factura sí); el % de recargo de tipos de IVA propios de la empresa en el total en vivo de la clásica.
- **B0-8 · Rectificativa contabilizada y anulación que deshace.** La rectificativa no se contabilizaba
  (el diario se quedaba con la factura original) y anular solo cambiaba el estado: el asiento, el
  stock descontado y el vencimiento seguían vivos, y la factura anulada se podía cobrar y remesar.
  Ahora la rectificativa encola la **diferencia** con la original (con importes negativos si la rebaja;
  `PosterDocumento.Normalizar` pasa cada apunte negativo a la columna contraria), copia los **plazos**
  de la original repartiendo el nuevo total, se queda con sus **cobros** (`IReasignacionCobros`) y
  mueve el **stock** solo por la diferencia de cantidades. Anular genera el **contrasiento** (o cancela
  el pendiente), **devuelve el stock** (`TipoMovimientoStock.DevolucionVenta`) y la saca de cartera;
  se niega si tiene cobros (409, con la pista de deshacerlos) o si es una rectificativa. Cobro, remesa
  SEPA y Cuaderno 19 rechazan u omiten la factura anulada o rectificada. **Nuevo** `DELETE
  /tesoreria/movimientos/{id}` para deshacer un cobro o pago (antes no había forma). UI: la ficha de
  factura (React y clásica) lista los cobros con «Deshacer» y ofrece «Anular…» (React no lo tenía) y
  «Rectificar…» con **todas** las líneas de la original y su artículo (antes solo la primera y sin
  artículo, así que la rectificativa habría devuelto al almacén toda la mercancía). Arreglado de paso:
  la clásica no enviaba el artículo de las líneas de factura, pedido y presupuesto (esas facturas no
  descontaban stock ni distinguían bienes de servicios para el recargo) y elegir un artículo en el
  pedido de venta clásico fallaba; `LineaFacturaDto` expone `ProductoId`, con lo que «Duplicar» lo
  conserva. Tests: `AnulacionYRectificativaTests` (14), `RectificativaVencimientosTests` (3),
  `NormalizarApuntesTests` (2), `MovimientoTests` (+2), React `anulacion-rectificativa.test.tsx` (5) y
  clásica `anulacionRectificativa.test.ts` (8).
  *(Lo que quedaba pendiente lo resolvieron B0-9 y B0-10: el stock y el libro único, y que anular
  libere el pedido, el presupuesto y el proyecto.)*
- **B0-9 · Un solo libro de existencias.** Había dos stocks sin conexión: el «simple» de la ficha
  (Catálogo, que movían la factura, el ticket, la anulación y la ficha) y el de almacén (Inventario, que
  movían el albarán, las compras y los movimientos de almacén). Un artículo vendido con pedido + albarán
  + factura salía dos veces (una en cada libro), el albarán no encontraba el stock guardado en una
  ubicación o un lote (la reserva no los fija) y una compra recibida sin almacén no entraba en ninguno.
  Ahora **Inventario es el único libro**: la ficha lee su total (`ILibroExistencias`) y sus movimientos
  van al **almacén por defecto** (el primero activo o «Almacén general» `GEN-…`, creado si falta);
  factura, ticket y albarán sacan por **FEFO** (hoy `ReglaReparto`, compartida con el picking) entre todas las
  ubicaciones y lotes y, si no hay stock, dejan la existencia en negativo en vez de fallar; la línea de
  factura guarda `CantidadEntregada` (lo ya servido con albarán) y solo saca el resto; la anulación y la
  rectificativa devuelven a la ubicación y el lote de donde salió (por la referencia del documento); la
  recepción de compra sin almacén entra en el almacén por defecto. Las líneas de abono (precio negativo)
  no mueven stock. Migraciones: `UnificarLibroExistencias` (traslada el stock y el histórico de la ficha;
  en los artículos con stock en los dos libros conserva el de almacén y anota la cifra de la ficha con un
  ajuste 0) y `LineaFacturaCantidadEntregada` (rellena lo entregado en las facturas ya emitidas desde
  pedidos). Borrar la cuenta borra también el inventario de la empresa. UI: los tipos de movimiento
  salen con nombre legible (clásica y React). Tests: `LibroUnicoExistenciasTests` (8), `ReglaRepartoTests`
  (5), `LineaEntregadaTests` (3), React `inventario.test.tsx` (+1).
- **B0-10 · Facturar lo entregado o recibido, y presupuesto que se convierte una vez.**
  - *Antes:*
    - facturar un pedido de venta facturaba el pedido entero, aunque solo se hubiera entregado una
      parte, y el pedido quedaba «Facturado» para siempre;
    - en compras pasaba igual con lo recibido;
    - un presupuesto se podía convertir en pedido y además facturar (o en dos pedidos);
    - anular la factura no liberaba el pedido, el presupuesto ni el proyecto, y anular el gasto no
      liberaba el pedido de compra.
  - *Ventas, ahora:*
    - con albaranes se factura lo entregado y aún sin facturar, en tantas facturas como haga falta;
      sin albaranes (venta directa) se factura todo y la mercancía sale con la factura;
    - los cargos fijos (portes…) van solo en la primera factura y los porcentuales en cada una;
    - cada facturación queda anotada (`facturacion_pedido_venta`), y anular la factura la deshace: el
      pedido vuelve a estar pendiente de facturar, los cargos fijos vuelven a la siguiente factura y,
      en venta directa, el stock devuelto se vuelve a reservar;
    - la misma anulación reabre el presupuesto y desenlaza el proyecto.
  - *Compras, ahora:*
    - se factura lo recibido y aún sin facturar, o todo si aún no ha llegado nada;
    - un pedido facturado admite recepciones;
    - anular el gasto libera el pedido (puerto `IOrigenGasto`).
  - *Presupuesto, ahora:* se convierte una sola vez (`pedido_venta_id`) y vuelve a borrador si se
    cancela su pedido sin facturar o se anula su factura.
  - *Migraciones:*
    - `FacturacionPorEntregasYPresupuestoUnico`: libera lo facturado con facturas ya anuladas, anota la
      factura vigente de cada pedido y acepta los presupuestos ya convertidos en pedido;
    - `FacturacionPorRecepciones`: sin relleno, porque los pedidos de compra no guardaban su gasto.
  - *UI (clásica y React):*
    - «Facturar entregas» / «Facturar recepciones» solo cuando hay algo por facturar;
    - columna Facturado y lista de facturas del pedido;
    - presupuesto «Convertir en pedido» y estado «En pedido»;
    - «Recibir» en pedidos de compra facturados con mercancía pendiente.
  - *Tests:*
    - `FacturacionPorEntregasTests` (9);
    - `FacturacionPedidoVentaTests` (6);
    - `PedidoCompraTests` (+3, sustituye 1);
    - `LibroUnicoExistenciasTests` (2 adaptados a facturar solo lo entregado);
    - React: `ventas.test.tsx` (+3), `compras-pedidos.test.tsx` (+1), `factura-proveedor.test.tsx`
      (adaptado).
- **B0-11 · Conciliación React casa los cobros como cobros.** La pantalla React de conciliación esperaba
  `tipo: "Factura"`, pero el servidor manda `"Cobro"` o `"Pago"`. Por eso cada abono casado con una
  factura se enviaba a `/pagos` como si fuera el pago de un gasto. Además, la columna decía «Pago de»
  ante una factura. Ahora `Cobro` va a `/cobros` con `facturaId` y `Pago` a `/pagos` con `gastoId`, por
  el importe en positivo; el tipo queda tipado (`"Cobro" | "Pago"`). La clásica ya lo hacía bien. Tests:
  React `tesoreria2.test.tsx`: el test de cobro estaba escrito con el tipo equivocado y ahora usa el
  del servidor; uno nuevo cubre el pago.
- **B0-12 · Tipos de IVA en React con las 14 clases.** La pantalla React solo conocía 6 clases y
  trataba como «sin porcentaje» todo lo que no fuera Ordinario o Importación. Al editar un tipo de
  Criterio de caja, REAGP (compensación del 12 %) u OSS:
  - el selector saltaba a otra clase;
  - el porcentaje se ocultaba y se guardaba a **0**;
  - la mención legal que esas clases exigen no se podía escribir.
  
  Ahora ofrece las 14 clases de `ClaseIva`, con la misma regla de porcentaje que el servidor y la
  mención en todas salvo Ordinario e Importación. La mención se conserva al guardar y una clase
  desconocida no se pierde. Tests: React `tipos-iva.test.tsx` (6), nuevo.
- **B0-13 · Precios con 4 decimales.**
  - *Antes:* la UI admitía 4 decimales, pero se perdían 2 sin avisar en:
    - las columnas del artículo (`precio_unitario`, `precio_compra`), su histórico y la línea del pedido
      de compra, que eran `numeric(12,2)` o `(14,2)`;
    - el dominio, que redondeaba a 2 el precio de cada proveedor, el de la línea del pedido de compra y el
      de venta, el neto de la tarifa y el precio por unidad de compra o de venta;
    - los PDF, que imprimían el precio unitario con 2.
  - *Ahora:*
    - todos los precios unitarios van en `numeric(14,4)`;
    - `Redondeo.Precio` los fija a 4 al crearlos (también en factura, presupuesto y periódica, para que
      memoria y base coincidan);
    - los importes siguen a 2;
    - los PDF imprimen de 2 a 4 decimales (`Redondeo.FormatearPrecio`);
    - las dos UI muestran el precio unitario con sus decimales (`eurPrecio`) y sus campos de precio
      aceptan 4 (`step 0.0001`).
  - *Migraciones:* `PreciosCuatroDecimales` (Catálogo) y `PrecioPedidoCompraCuatroDecimales` (Compras);
    solo amplían la columna, sin pérdida.
  - *Fuera de alcance:* la tarifa por hora del personal sigue a 2 decimales.
  - *Tests:*
    - unitarios: `PreciosCuatroDecimalesTests` (9), `PrecioPedidoCompraTests` (1),
      `PrecioPedidoVentaTests` (1);
    - integración: `PreciosCuatroDecimalesTests` (3), ida y vuelta por la API y la base de datos;
    - React: `format.test.ts` (+1).
- **B0-14 · FEFO sin lotes caducados y recuento que respeta lo movido.**
  - *Antes:*
    - FEFO sacaba primero el lote con la caducidad más antigua, aunque ya estuviera caducado: facturas,
      albaranes y picking servían al cliente mercancía caducada;
    - `/inventario/fefo` lo ponía el primero, como el que «debe salir»;
    - aplicar un recuento fijaba la existencia a lo contado, así que lo que entró o salió después de
      abrirlo (con la foto ya hecha) desaparecía del stock.
  - *Ahora:*
    - lo que se sirve a un cliente (factura, ticket, albarán, reserva servida, picking) se salta los lotes
      con caducidad anterior a la fecha de salida;
    - si solo queda stock caducado, la venta no se bloquea: sale en negativo de la existencia general y
      lo caducado queda a la vista;
    - mermas y ajustes de la ficha sí sacan primero lo caducado;
    - un lote pedido expresamente sale aunque esté caducado;
    - el plan de picking informa de las unidades caducadas (`Caducado`), y las dos UI lo muestran;
    - `/inventario/fefo` marca los caducados y los deja al final;
    - el recuento suma la diferencia (contado − foto) al stock del momento de aplicar;
    - la hoja abierta muestra el stock de ahora cuando difiere de la foto («ahora X», en las dos UI).
  - *Tests:*
    - unitarios: `ReglaRepartoTests` (+3);
    - integración: `FefoCaducadosYRecuentoTests` (6) — factura, factura con solo caducado, merma,
      picking, lista FEFO y recuento con movimiento tras la foto;
    - React: `inventario.test.tsx` (+1).
- **B0-15 · Remesa de adeudos por vencimiento, guardada y sin duplicados.**
  - *Antes:*
    - la remesa SEPA y el Cuaderno 19 cobraban el pendiente de la factura entera en un solo adeudo, en
      la fecha de cobro elegida, aunque la factura fuera a 30/60/90;
    - nada quedaba guardado: la misma factura se podía remesar dos veces y el banco la cargaría dos;
    - una factura remesada se podía anular mientras el banco aún podía cargarla;
    - no había forma de registrar el cobro de la remesa ni sus devoluciones.
  - *Ahora:*
    - un adeudo por vencimiento pendiente, cargado en su fecha (un bloque por fecha de cargo) y con
      `EndToEndId` «referencia-n»; se eligen plazos sueltos, documentos enteros o un corte por fecha;
    - la remesa se guarda numerada (`RemesaAdeudos`) con su fichero; un plazo solo va en una remesa viva
      (comprobado en la aplicación y con índice único parcial en BD);
    - ciclo Generada → Cobrada (un cobro por adeudo) / Anulada (libera), y devolución de un adeudo
      (deshace su cobro y libera el plazo);
    - no se anula una factura en remesa generada (`factura.en_remesa`) ni se borra a mano un cobro de
      remesa (`movimiento.de_remesa`);
    - el Cuaderno 19 usa la misma selección, se guarda igual y lleva bloques por fecha de cargo;
    - las dos UI listan vencimientos (con «En remesa nº N» / «Sin domiciliación») y las remesas
      generadas con descargar, cobrar, anular y devolver. En la clásica, el aviso de «configura el IBAN»
      salía siempre tras entrar; ahora lee los datos de cobro reales.
  - *Pendiente:* los informes de cartera siguen repartiendo lo cobrado FIFO (ver `cartera-multiplazo.md`).
  - *Tests:*
    - unitarios: `RemesaAdeudosTests` (6);
    - integración: `RemesaPorVencimientoTests` (10);
    - React: `tesoreria2.test.tsx` (selección por vencimiento; remesas generadas con devolver y cobrar).
- **B0-16 · VERI*FACTU: QR y leyenda según la modalidad, huella de anulación oficial y cadena sin bifurcar.**
  - *Antes:*
    - toda factura llevaba QR y la leyenda «VERI*FACTU», aunque no se remitía nada a la AEAT y también
      en empresas del SII (que están fuera del reglamento);
    - la huella de anulación no seguía la cadena oficial (sin fecha de expedición y con un campo de
      más) y no guardaba su registro anterior;
    - dos emisiones o anulaciones simultáneas leían el mismo último registro y bifurcaban la cadena;
      el último registro se decidía por reloj;
    - el ticket de 80 mm no llevaba QR.
  - *Ahora:*
    - `Empresa.ModalidadFacturacion` (`NoVerifactu` por defecto, `Verifactu`, `Sii`), con
      `PUT /empresas/actual/modalidad-facturacion` y selector en las dos UI (clásica: Datos maestros →
      Empresa → Sistema de facturación; React: Empresa). Factura y ticket: QR no VERI*FACTU sin
      leyenda / QR VERI*FACTU con leyenda / nada en el SII;
    - huella de anulación con la cadena oficial (comprobada con los ejemplos de la AEAT) y
      `huella_anterior_anulacion` guardada (migración `VerifactuCadenaAnulacion`);
    - bloqueo `pg_advisory_xact_lock` por empresa desde que se lee el último registro hasta que se
      guarda el nuevo (`DbContextBase.AbrirTransaccionAsync`); el último registro es el extremo de la
      cadena, no el más reciente por reloj;
    - el DTO de la factura expone el registro de anulación y la ficha clásica lo muestra.
  - *Tests:*
    - unitarios: `VerifactuTests` (+3, ejemplos oficiales de alta y anulación y URL no VERI*FACTU),
      `AnulacionTests` (+1), `EmpresaModalidadFacturacionTests` (5);
    - integración: `VerifactuCadenaYModalidadTests` (9) — 8 emisiones simultáneas y emisiones con
      anulaciones simultáneas en una sola cadena (sin el bloqueo, fallan), encadenado de la anulación,
      PDF por modalidad en factura y ticket, modalidad desconocida;
    - React: `empresa.test.tsx` (+1).
- **B0-17 · Ficheros 347, 349 y 190 con el diseño de registro de la AEAT.**
  - *Antes:*
    - 347:
      - clave en la posición 99 (va en la 82);
      - provincia «99» fija y en 76-77 (va en 77-78, con el tipo de hoja «D» en la 76);
      - trimestres desde la 100 (van desde la 136, con los inmuebles intercalados);
      - numéricos que no aplicaban en blanco;
      - el importe restaba el IRPF;
      - entraban los documentos con retención y los terceros intracomunitarios o extranjeros.
    - 349:
      - NIF-IVA en 18-34, nombre en 35-74, clave en 75 y base en 76-88 (van en 76-92, 93-132, 133 y
        134-146);
      - total del tipo 1 con signo y desplazado;
      - un NIF-IVA español contaba como intracomunitario;
      - una base negativa salía en positivo.
    - 190: total de retenciones con signo en 161-176 (va sin signo en 161-175).
    - Los tres ficheros: sin teléfono ni nº de justificante, sin poder hacer una sustitutiva, y el
      contacto era siempre la razón social.
  - *Ahora:*
    - `FicheroModelo347`/`349`/`190` con las posiciones del diseño publicado (contrastadas: 347
      clave 82, provincia y país 77-80, totales 136-185, BDNS 300-305; 349 clave 133, base 134-146;
      190 totales 145-175);
    - numéricos a ceros;
    - bloque común de presentación (`RegistroAeat.DatosPresentacion`): teléfono de la empresa,
      contacto, nº de justificante (`PresentacionAeat`: por defecto modelo + ejercicio + periodo +
      0001) y sustitutiva;
    - `IdentificadorAeat` (NIF sin prefijo ES, NIF-IVA de otro Estado miembro con Grecia como EL,
      teléfono de 9 cifras) y `ProvinciasAeat.Resolver` (código postal o nombre);
    - el 347 usa el total de la factura y excluye retenciones y terceros de fuera de España, contando
      los documentos excluidos; un gasto sin ficha entra con su NIF;
    - el 349 separa las bases negativas en `Rectificaciones`;
    - los endpoints de fichero admiten `justificante`, `sustituye` y `contacto` (400 si están mal);
    - UI clásica y React: provincia, trimestres, avisos y diálogo de presentación; el 347 de React ya
      muestra la rejilla, antes solo descargaba;
    - el botón del modal clásico vuelve a «Guardar» en cada apertura: antes se quedaba con el texto
      del último modal que lo cambió.
  - *Criterio a confirmar con la gestoría:* las ventas con retención de IRPF se excluyen del 347
    (criterio práctico más extendido; la DGT tiene consultas sobre profesionales).
  - *Tests:*
    - unitarios: `Modelo347FicheroTests` (5), `Modelo347CalculoTests` (4), `AeatPresentacionTests`
      (36 casos), `Modelo349Tests` (+3) y `RetencionesIrpfTests` (posiciones del 190);
    - integración: `FicherosAeatInformativasTests` (9);
    - React: `informes.test.tsx` (+3).

## Módulos de la auditoría (después del Bloque 0)

Decisiones tomadas por el usuario (19/12/2026), ver §1.4 de la matriz:

- **D2 · Rama de octubre:** se trae su código pieza a pieza dentro de cada módulo, sin fusionar
  ramas.
- **D3 · UI:** todo lo que se toque se hace en React, con una ficha común con pestañas; la pantalla
  clásica equivalente se retira al dejar la de React completa.
- **D4 · Tercero:** «Sujeto + rol». Contactos, direcciones, teléfonos, emails y bancos en el Sujeto;
  los datos de cada empresa del grupo, aparte.
- **D13 · Nombre:** el producto es **Core Evolution**, de **Map Technology**. Primero lo que ve el
  cliente (a); el renombrado interno del código, la base y los servicios, más tarde (b).
- **Orden:** Terceros → Artículos → Almacén → Ventas → Compras → Tesorería → Impuestos →
  Contabilidad → Informes.

- **D13(a) · Nombre visible Core Evolution.**
  - *Antes:* la UI, el PDF y la API ya decían Core Evolution, pero el instalador, los scripts de
    arranque y demo, el paquete de tienda, el usuario y la empresa de demo, la exportación de datos,
    las copias, el remitente por defecto y las cabeceras de los webhooks seguían diciendo ALXOR.
  - *Ahora:*
    - instalador, `arrancar.ps1`, `datos-demo.ps1/.py` y paquete de tienda: «Core Evolution»; los
      servicios de Windows se muestran como «Core Evolution» y «Core Evolution - PostgreSQL»;
    - demo: usuario `demo@coreevolution.es` y empresa «Estudio Demo Core Evolution SL» (en una base
      sembrada antes sigue existiendo el usuario antiguo);
    - exportación `core-evolution-export-aaaammdd.json` (API) y `core-evolution-datos.json` (clásica);
    - copias `core-evolution_…backup`; las antiguas `alxor_…` se siguen listando, descargando y podando;
    - webhooks con `X-CoreEvolution-Firma/Evento/Entrega` y, con el mismo valor, las `X-Alxor-*`
      para no romper receptores ya integrados;
    - remitente por defecto `no-responder@coreevolution.local`.
  - *Se queda para D13(b), porque cambiarlo rompe instalaciones existentes:* proyectos y espacios de
    nombres `AlxorCore.*`, base `alxor`, rol `alxor_app`, servicios `ALXOR-Core`/`ALXOR-Postgres`,
    emisor y audiencia del JWT y la clave `alxor.sesion` del navegador.
  - *Interfaz React recompilada:* `wwwroot/app` no se había vuelto a generar desde antes del
    Bloque 0; ahora lleva los arreglos de React de B0-1, B0-11, B0-12, B0-13 y B0-17.
  - *Tests:* `MarcaVisibleTests` (8 casos) y nombre del fichero en `TercerosEndpointsTests`.

- **T1 · Ficha React con pestañas y Sujeto como identidad.**
  - *Antes:* el sujeto (identidad fiscal) existía pero había que vincularlo a mano; cliente,
    proveedor y agricultor del mismo NIF eran fichas sueltas con su propia razón social; el NIF no se
    validaba; las fichas React eran formularios planos con 8 campos de 28 (cliente) y 7 de 20
    (proveedor).
  - *Ahora:*
    - alta, edición e importación asignan el sujeto solas: un NIF ⇒ un sujeto por grupo, razón social
      y NIF compartidos entre sus fichas, **nombre comercial** propio de cada ficha;
    - NIF validado (DNI, NIE, CIF, K/L/M; NIF-IVA y extranjeros según el país) al darlo de alta o
      cambiarlo: 400 `tercero.nif_invalido` con un mensaje claro; las fichas antiguas con NIF mal se
      siguen pudiendo editar;
    - `GET /sujetos/identificar` (aviso antes de guardar) y `GET /sujetos/{id}/roles`;
    - importación CSV con columnas código, nombre comercial, NIF-IVA y país;
    - migración `SujetoPorTercero` con relleno idempotente de las bases en uso (sujeto por NIF,
      nombre distinto → nombre comercial);
    - ficha React común (`Ficha.tsx`) con pestañas Datos · Contacto · Comercial/Compra y pago ·
      Fiscal · Bancos, todos los campos, buscador en la lista, aviso de NIF compartido y salto a la
      pestaña del error; agricultor con nombre comercial.
  - *Tests y datos que se han corregido:* los tests y la demo usaban NIF con la letra o el dígito de
    control mal (p. ej. `B12345675`, `P4400900J`, `77889900X`); se han puesto los correctos. Los
    tests que daban de alta clientes distintos con el mismo NIF ahora les dan NIF distintos.
  - *Sigue en T2…T7:* teléfonos, emails y personas de contacto del sujeto (T2), riesgo y bloqueos
    (T3, T6), bancos y mandatos SEPA del sujeto (T4), retirada de las fichas clásicas (T5).

- **T2 · Contacto del tercero en su sujeto.**
  - *Antes:*
    - el proveedor no tenía teléfono, y ningún tercero tenía móvil, fax ni web;
    - había un solo email por ficha, sin decir para qué documentos;
    - las personas de contacto y las direcciones existían en la API pero ninguna ficha las mostraba, y
      a las direcciones les faltaba quién recibe y el horario de entrega;
    - emails, teléfonos y códigos postales no se validaban;
    - para enviar un documento había que escribir el email cada vez.
  - *Ahora:*
    - teléfono, móvil, fax y web en el sujeto, comunes a todas las fichas del NIF;
    - emails por documento (General, Facturas, Presupuestos, Pedidos, Albaranes, Pagos);
    - personas con departamento y notas, y una sola principal;
    - direcciones con uso, quién recibe, teléfono, horario e instrucciones, y una predeterminada por uso;
    - email, teléfono, web y código postal validados, con la provincia sacada del CP;
    - `PUT /sujetos/{id}/contactabilidad`, que lo guarda todo o nada;
    - destinatarios recomendados para cada documento: factura, presupuesto, pedido y albarán se envían
      sin escribir el email, o a varios emails escritos;
    - fichas React con las pestañas Contacto, Personas y Direcciones, y el domicilio en Datos;
    - la pantalla clásica propone el email al enviar un documento.
  - *Fuera de T2, a propósito:*
    - el idioma de los documentos va con la impresión multidioma de Ventas;
    - elegir la dirección de envío en pedidos y albaranes es de Ventas;
    - IBAN, BIC y mandatos SEPA del sujeto son T4;
    - el envío de facturas por email aún no tiene botón en ninguna pantalla (solo la API); se añade
      con Ventas.
  - *Tests:*
    - unitarios: `MediosContactoTests`, `ContactabilidadSujetoTests` y `ContactoTerceroTests`;
    - integración: `ContactoTerceroEndpointsTests`;
    - React: `fichas-terceros.test.tsx` y `ContactoSujeto.test.ts`.

- **T3a · Cliente: condiciones de venta, notas y potencial.**
  - *Antes:*
    - la ficha de cliente no tenía observaciones;
    - no se podía distinguir un cliente potencial de uno real;
    - pronto pago, portes e Incoterm se escribían en cada factura, y el pedido no tomaba nada de la
      ficha, ni siquiera el comercial;
    - la lista de Incoterms estaba copiada en dos sitios.
  - *Ahora:*
    - la ficha guarda pronto pago, portes, Incoterm, observaciones para documentos, notas internas y la
      marca de potencial;
    - factura, pedido y pedido desde presupuesto toman de la ficha lo que no indican, y lo indicado
      manda (cadena vacía = «sin»);
    - a un cliente potencial solo se le hacen presupuestos;
    - la ficha React tiene la pestaña Notas;
    - la factura clásica propone las condiciones al elegir cliente;
    - la importación CSV lee las columnas nuevas;
    - un solo catálogo de Incoterms en `Nucleo.Comun`.
  - *Fuera de T3a, a propósito:*
    - descuento comercial de línea: ya lo cubren los cargos/abonos por cliente y lo cubrirán las tarifas
      por cliente;
    - el lugar del Incoterm va con el comercio exterior de Ventas;
    - no hay endpoint aparte de condiciones: la ficha (`GET /clientes/{id}`) ya las devuelve;
    - idioma, divisa, cliente de facturación, EORI, criterio de facturación, copias y anticipo van a
      Ventas; los días de cobro, a T6; el seguro de crédito, a Tesorería.
  - *Tests:*
    - unitarios: `ClienteCondicionesVentaTests`;
    - integración: `ClienteCondicionesVentaTests`;
    - React: `fichas-terceros.test.tsx`, `ventas.test.tsx` y `clasica/condicionesVentaCliente.test.ts`.

- **T3b · Cliente: régimen de IVA, modelo 347 y DIR3.**
  - *Antes:*
    - la ficha no decía cómo tributan las ventas al cliente: a uno intracomunitario o de exportación
      había que acordarse de cambiar el IVA de cada línea, y la factura React ni siquiera ofrecía INTRA
      o EXPORT;
    - no se podía sacar a un cliente del 347;
    - los DIR3 de una Administración pública eran opcionales y sin formato, y FACe rechazaba luego la
      factura;
    - el presupuesto solo conocía los cuatro tipos de IVA fijos;
    - la importación CSV y Excel perdía las columnas con tilde («Código postal», «Población»).
  - *Ahora:*
    - régimen de IVA en la ficha (general, intracomunitario, exportación, exento, ISP), coherente con el
      domicilio y el NIF-IVA;
    - factura (con cargos y pronto pago), pedido y presupuesto ponen el tipo del régimen en las líneas
      sujetas, con su mención y sin recargo; sin tipo activo de esa clase, error claro;
    - casilla «Excluir del modelo 347» con su aviso en el informe (React y clásica);
    - DIR3 obligatorios y validados, sin bloquear fichas antiguas que no los tocan;
    - pestaña Fiscal React completa; editores de venta React y factura clásica muestran el IVA del
      régimen y sus totales;
    - presupuesto con el catálogo de IVA de la empresa;
    - importación CSV con `régimen IVA` y `excluir 347`, y cabeceras con tilde reconocidas
      (`Nucleo.Comun.TextoPlano`);
    - demo: el ayuntamiento como AAPP con DIR3 y un cliente italiano intracomunitario.
  - *Fuera de T3b, a propósito:*
    - servicios a clientes de la UE (clave S del 349, art. 69 LIVA) y el resto de casuísticas de
      sujeción por servicios van al módulo de Impuestos;
    - la rectificativa respeta el IVA de la factura que corrige, y el ticket (consumidor final) no usa
      el régimen;
    - el proveedor (su régimen y su exclusión del 347) es T5;
    - la exención por destino (certificado de exención, zona franca) va con Impuestos.
  - *Tests:*
    - unitarios: `ClienteFiscalTests`, `RegimenIvaVentaTests`, `Modelo347CalculoTests`;
    - integración: `ClienteFiscalTests` e `ImportacionCsvEndpointsTests` (cabeceras con tilde);
    - React: `fichas-terceros.test.tsx`, `ventas.test.tsx`, `Facturas.test.tsx`, `informes.test.tsx` y
      `clasica/regimenIvaCliente.test.ts`.

- **T3c · Cliente: riesgo completo.**
  - *Antes:*
    - un único límite de riesgo sin historia: no se sabía quién lo cambió, cuándo ni por qué, y
      cualquiera con acceso a la ficha podía subirlo;
    - sin avales;
    - el riesgo solo sumaba facturas pendientes y cartera inicial (con una consulta por factura), sin
      lo servido sin facturar ni lo pedido sin servir, sin separar lo vencido y sin restar abonos;
    - solo se controlaba al emitir la factura: un pedido por encima del límite se confirmaba sin más;
    - en modo bloqueo nadie podía vender por encima del límite, ni siquiera con autorización;
    - React no mostraba el aviso de riesgo y la ficha no enseñaba cuánto debía el cliente.
  - *Ahora:*
    - límite con **historial** (fecha, antes, después, motivo y usuario), migración que rellena el de
      los límites existentes y permiso propio **`riesgo.gestionar`** (en ficha, alta, importación y
      endpoint propio);
    - **avales** con entidad, importe, referencia, vigencia y notas; el riesgo no cubierto se ve como
      descubierto;
    - **riesgo desglosado** (`CalculoRiesgoClientes`): vencido y por vencer por plazos, abonos, cartera
      inicial, servido sin facturar y pedido sin servir con IVA; la empresa decide si estos dos últimos
      suman; estado holgado, cerca (80 %) o superado; cálculo en bloque;
    - **control al confirmar el pedido** además de al emitir la factura, sin contar dos veces el pedido
      que se factura;
    - **forzar con permiso** `riesgo.forzar` y la cabecera `X-Forzar-Riesgo`;
    - API: `/clientes/{id}/riesgo`, `/clientes/riesgos`, `/clientes/{id}/credito`,
      `/clientes/{id}/limite-riesgo`, `/clientes/{id}/avales` y alcance en `/empresas/actual/control-riesgo`;
    - React: pestañas **Riesgo** y **Avales** en la ficha, columna de riesgo en la lista, sección
      «Riesgo de clientes» en Empresa, y diálogo de bloqueo (con «Continuar con la venta» si hay permiso) y
      de aviso en pedidos y facturas;
    - demo: tres clientes con límite e historial y uno con aval.
  - *Fuera de T3c, a propósito:*
    - límite por empresa (va con las condiciones por empresa, T6);
    - aseguradora de crédito, efectos descontados y anticipos (Tesorería);
    - control en presupuesto, albarán y ticket (Ventas; el albarán no cambia el riesgo porque el pedido
      ya cuenta);
    - historial del límite del proveedor (T5);
    - informe de riesgo imprimible (Informes de terceros, T7).
  - *Tests:*
    - unitarios: `CreditoClienteTests`, `RiesgoPedidoVentaTests`, `SituacionRiesgoTests`;
    - integración: `RiesgoClienteEndpointsTests` y los que ya había de riesgo y cartera;
    - React: `riesgo-cliente.test.tsx`, `api.test.ts`, y los ajustes de `fichas-terceros.test.tsx`,
      `ventas.test.tsx` y `Facturas.test.tsx`.

- **T4a · Cuentas bancarias del tercero.**
  - *Antes:*
    - el IBAN estaba en dos sitios sin relación: un campo en cada ficha (cliente, proveedor,
      agricultor) y una lista de cuentas del sujeto que nada usaba;
    - solo se comprobaba la longitud: un IBAN con los dígitos de control mal pasaba y el banco
      devolvía la remesa;
    - sin banco, una única marca de predeterminada para cobrar y pagar, y sin titular ni BIC en las
      transferencias (`NOTPROVIDED` siempre);
    - la ficha de agricultor era un formulario plano que no enseñaba código, domicilio, país,
      actividad ni fecha de alta.
  - *Ahora:*
    - **una sola fuente**: las cuentas son del sujeto y las comparten todas sus fichas; el `iban` de la
      API de cada ficha es la cuenta predeterminada de su uso (cobros para el cliente, pagos para
      proveedor y agricultor) y escribirlo crea o reutiliza esa cuenta;
    - **IBAN validado** (longitud por país, módulo 97 y control del CCC español) con el motivo del
      error; **banco y BIC propuestos** desde el IBAN; titular, notas y baja;
    - **predeterminada por uso** (cobros y pagos), sin IBAN repetidos en el sujeto;
    - migración que pasa los IBAN de las fichas a cuentas sin perder ninguno (incluidos los inválidos
      y los de varias fichas del mismo NIF), probada ida y vuelta;
    - **transferencias SEPA y confirming** con la cuenta de pagos, su BIC y el titular como
      beneficiario; remesas y transferencias dejan fuera, con motivo, las cuentas inválidas o fuera de
      SEPA;
    - el IBAN de las cuentas propias (Tesorería) y el de cobro de la empresa usan la misma validación;
    - API `GET/PUT /sujetos/{id}/bancos` (guardado completo y atómico) y `GET /comprobar-iban`; la regla
      «IBAN obligatorio» se aplica al guardar las cuentas; importación CSV de clientes y proveedores con
      IBAN validado;
    - React: pestaña **Bancos** en cliente, proveedor y agricultor (comprobación al salir del campo,
      banco y BIC propuestos, aviso de cuentas compartidas); **ficha de agricultor con pestañas**;
    - UI clásica: la ficha del sujeto enseña banco, BIC, titular y uso, y su edición ya no borra notas
      ni marcas;
    - demo: un cliente con dos cuentas (una con notas) y otro con titular distinto.
  - *Fuera de T4a, a propósito:*
    - mandatos SEPA por cuenta (CORE/B2B, secuencia, caducidad, impreso) y titular y BIC del deudor en
      la remesa (T4b);
    - cuenta elegida por empresa del grupo en lugar de `IbanDomiciliacion` (condiciones por empresa,
      T6);
    - maestro editable de entidades bancarias (T7).
  - *Tests:*
    - unitarios: `CuentaBancariaTests` (IBAN, BIC, entidad, marcas, bajas), y ajustes de
      `AgricultorTests` y `ContactabilidadSujetoTests`;
    - integración: `BancosSujetoEndpointsTests` (14) y ajustes de `ContactabilidadSujetoEndpointsTests`
      y `TesoreriaEndpointsTests`;
    - React: `BancosSujeto.test.ts` (21) y `fichas-terceros.test.tsx` (pestaña Bancos, altas con y sin
      NIF existente, errores).

- **T4b · Mandatos SEPA.**
  - *Antes:*
    - el mandato eran dos campos de la ficha del cliente (referencia y fecha), iguales para todas las
      empresas del grupo, sin cuenta, sin esquema y sin estado;
    - la remesa pedía a mano un esquema y una secuencia para todos los recibos: un cliente nuevo y uno
      de hace años iban los dos como `FRST` o los dos como `RCUR`, y un cliente B2B podía ir en una
      remesa CORE;
    - no había impreso para que el cliente firmara la orden de domiciliación;
    - el identificador de acreedor de la empresa no se validaba (los tests usaban uno imposible), y el
      Cuaderno 19 ponía el identificador SEPA donde va el NIF + sufijo.
  - *Ahora:*
    - **`MandatoSepa`** por empresa y sujeto, en una de sus cuentas: referencia (UMR) única en la
      empresa y con caracteres SEPA, automática si se deja vacía (`B12345678-001`), esquema CORE/B2B,
      tipo recurrente o único, firma, baja con motivo, reactivar, eliminar si no se presentó;
    - **estado calculado** del uso en las remesas: vigente, pendiente de firma, sin cuenta, usado,
      **caducado a los 36 meses** sin adeudos, de baja;
    - **secuencia por adeudo**: `FRST` el primero del mandato, `RCUR` los siguientes (también dentro de
      la misma remesa), `OOFF` el de pago único, que se consume; `PmtInf` por cargo y secuencia;
    - **modificaciones del mandato** comunicadas al banco en el siguiente adeudo: referencia anterior,
      cuenta anterior del mismo banco o `SMNDA` (y `FRST`) si cambió de banco; esquema y tipo no se
      cambian en un mandato ya presentado;
    - **esquema de la remesa** automático (B2B solo si todos los adeudos lo son) o elegido; los del otro
      esquema quedan fuera con el motivo; deudor = titular de la cuenta, con su BIC;
    - cada línea de remesa guarda mandato, referencia, IBAN y secuencia; la remesa resume la secuencia
      (o `VARIAS`);
    - **impreso PDF** de la orden de domiciliación (texto legal CORE o B2B, acreedor, deudor, cuenta,
      tipo de pago, firma);
    - **identificador de acreedor validado** (módulo 97 sobre el NIF, formato español de 16) y el C19
      con NIF + sufijo sacados de él;
    - la referencia y la fecha de la ficha siguen en la API como proyección del mandato de la empresa
      activa (UI clásica, CSV, integraciones); escribirlas crea o cambia el mandato;
    - migraciones `MandatosSepa` (pasa cada referencia de cliente a un mandato CORE en su cuenta de
      cobros) y `MandatoEnAdeudos` (rellena las líneas de remesa existentes), probadas ida y vuelta;
    - React: **mandatos en la pestaña Bancos** del cliente (tabla con estado y próxima secuencia,
      editor, baja, reactivar, eliminar, imprimir; alta junto con el cliente) y en **Remesas** el
      selector de esquema, la columna Mandato/Cuenta de cargo y la secuencia de cada adeudo;
    - UI clásica: esquema automático por defecto, sin secuencia, columna de mandato en vencimientos y
      detalle;
    - demo: identificador de acreedor de la empresa y dos mandatos firmados (CORE y B2B).
  - *Fuera de T4b, a propósito:*
    - cuenta y banco propio de cobro elegidos por empresa del grupo (T6);
    - devolución automática leyendo el fichero de rechazos del banco (pain.002 / R-transactions),
      junto con el resto de tesorería avanzada.
  - *Tests:*
    - unitarios: `MandatoSepaTests`, `IdentificadorAcreedorSepaTests` y `MandatoSepaDtoTests` (57 en
      total) y `RemesaAdeudosTests` (secuencia por línea);
    - integración: `MandatosSepaEndpointsTests` (10) y los de remesas, ficheros CSB, transferencias y
      bancos con un identificador de acreedor válido;
    - React: `fichas-terceros.test.tsx` (7 de mandatos), `tesoreria2.test.tsx` (esquema y secuencia) y
      `api.test.ts` (descarga de archivos).
- **T5a · Proveedor: condiciones de compra y parte fiscal.**
  - *Antes:*
    - la ficha de proveedor solo tenía identidad, contacto, bancos, forma de pago y retención;
    - el gasto ofrecía 4 IVA fijos (21/10/4/0), sin régimen del proveedor y sin su retención;
    - el pedido de compra no sabía nada del proveedor;
    - el 347 y el SII trataban igual a todos los proveedores.
  - *Ahora:*
    - **condiciones de compra**: pronto pago, portes (pagados/debidos), Incoterm, transportista
      habitual, plazo de entrega, pedido mínimo, observaciones para pedidos e internas;
    - **parte fiscal**: régimen de IVA (general, intracomunitario, importación, exento, inversión del
      sujeto pasivo, REAGP) coherente con país/NIF-IVA/territorio, IVA por defecto del catálogo, criterio
      de caja y excluir del 347;
    - el **gasto** toma el IVA del régimen o de la ficha (`IvaDeCompra`) y la retención de la ficha (un 0
      explícito manda); `gasto.regimen_iva_sin_tipo` si la empresa no tiene un tipo activo de esa clase;
    - el **pedido de compra** hereda Incoterm, portes, transportista (con nombre) y observaciones; la
      pantalla muestra la entrega prevista y avisa del mínimo;
    - al **facturar un pedido** se proponen el IVA y la retención del proveedor;
    - **347** sin los proveedores excluidos; **SII de recibidas** con clave 07/09/02/01 según la ficha;
    - `IIvaPorClase` elige el estándar por el orden del catálogo (REAGP12 antes que REAGP105);
    - importación CSV con las columnas nuevas;
    - React: ficha con **Compra y pago**, **Fiscal** y **Notas**; Gastos y Pedidos de compra con el IVA
      del catálogo y los datos del proveedor;
    - UI clásica: gasto, factura de pedido y pedido con lo de la ficha; selects de IVA y clave sin
      combo, porque el combo no reflejaba el valor puesto desde el código;
    - demo: cuatro proveedores (criterio de caja, intracomunitario alemán, asesora con IRPF, agricultor
      REAGP) y gastos enlazados a ellos;
    - migración `ProveedorCompraFiscal`, probada ida y vuelta.
  - *Fuera de T5a, a propósito:*
    - cuenta de gasto, días de pago y banco propio por empresa (T6);
    - idioma y divisa del proveedor (Compras);
    - autorrepercusión del ISP/intracomunitario en el 303 y la clave del 349 (Impuestos);
    - que el pedido de compra imponga el plazo o el mínimo más allá del aviso (Compras);
    - la ficha clásica de proveedor, que se retira en T5c.
  - *Tests:*
    - unitarios: `ProveedorCompraFiscalTests` (29), `IvaDeCompraTests` (16) y `SiiRecibidasTests`
      (clave por proveedor);
    - integración: `ProveedorCompraFiscalTests` (18);
    - React: `fichas-terceros.test.tsx` y `proveedor-compra.test.tsx`;
    - UI clásica: `proveedorCompra.test.ts`.
- **T5b · Tipos de acreedor con propuesta fiscal y lista de acreedores.**
  - *Antes:*
    - un acreedor era solo un proveedor con la casilla «Es acreedor» (cuenta 410);
    - nada decía si era un profesional, un arrendador o una aseguradora, y su retención y su IVA había
      que saberlos y ponerlos a mano;
    - los acreedores no tenían lista propia ni filtro.
  - *Ahora:*
    - **tipo de acreedor** (servicios, profesional, arrendador, suministros, transportista,
      comisionista, aseguradora, entidad financiera, Administración) con su cuenta de gasto orientativa;
    - al elegirlo se **propone la parte fiscal**: 15 % y G01 al profesional o comisionista persona
      física (DNI, NIE, comunidad de bienes o sociedad civil), 19 % y ARR al arrendador, exento a la
      aseguradora y al banco, IVA no sujeto a la Administración;
    - el tipo se borra si deja de ser acreedor; un tipo inválido da `proveedor.tipo_acreedor_invalido`;
    - `GET /proveedores/tipos-acreedor` y filtros `clase` y `tipoAcreedor` en la lista y en la búsqueda;
    - importación CSV con `tipo acreedor`, `acreedor` y `clave retencion`; la propuesta rellena lo vacío;
    - React: menú **Acreedores**, selector Todos/Proveedores/Acreedores con cuentas, filtro por tipo,
      «+ Nuevo acreedor», tipo en la pestaña Datos con la nota de lo propuesto; «Tipo de proveedor» pasa
      a llamarse «Categoría (tipo de tercero)»;
    - UI clásica: la lista filtra por clase y tipo;
    - demo: asesora profesional, arrendador con alquileres al 19 % y eléctrica de suministros;
    - una empresa que aún no ha abierto Tipos de IVA acepta los códigos estándar (`NOSUJETO`,
      `REAGP12`…): antes se rechazaban como `proveedor.iva_desconocido`;
    - migración `ProveedorTipoAcreedor`, probada ida y vuelta.
  - *Fuera de T5b, a propósito:*
    - que la cuenta de gasto del tipo sea la cuenta por defecto al contabilizar sus gastos (T6);
    - la subcuenta contable y los campos personalizados en la ficha React y la retirada de las fichas
      clásicas de cliente y proveedor (T5c).
  - *Tests:*
    - unitarios: `TipoAcreedorTests`;
    - integración: `AcreedoresTests` (5) y `ProveedorCompraFiscalTests` (+1, catálogo de IVA sin sembrar);
    - React: `acreedores.test.ts` (12) y `fichas-terceros.test.tsx` (+3).
- **T5c (1) · Ficha React completa: subcuenta, campos personalizados y obligatorios.**
  - *Antes:*
    - la subcuenta contable y los campos personalizados solo se veían y guardaban en las fichas clásicas;
    - la ficha React no marcaba ni comprobaba los campos que la empresa exige;
    - la ficha vivía dentro de la página de la lista, así que no se podía abrir sola;
    - el servidor dejaba asignar a un tercero la subcuenta de otro y se la quitaba sin avisar.
  - *Ahora:*
    - `FichaCliente` y `FichaProveedor` son componentes propios; las listas solo los abren;
    - pestaña Fiscal → **Contabilidad**: subcuenta de la contabilidad completa (propuesta, editable,
      renombrada con la razón social, 410 al pasar a acreedor) o la raíz común en la simple; respeta los
      permisos `contabilidad.leer` y `contabilidad.gestionar`;
    - pestaña **Datos adicionales** con los campos personalizados de la empresa;
    - obligatorios de serie (NIF, tipo, email, forma de pago, IBAN) con asterisco y comprobados antes de
      guardar, llevando a su pestaña;
    - `409 subcuenta.de_otro_tercero` al pedir la subcuenta de otro tercero.
  - *Fuera de T5c (1):* que la interfaz clásica abra esta ficha y la retirada de sus modales (T5c (2)).
  - *Tests:* React `ficha-completa.test.tsx` (15); integración `SubcuentasTercerosEndpointsTests` (+1).
- **T5c (2) · La interfaz clásica abre la ficha React; se retiran sus fichas de cliente y proveedor.**
  - *Antes:* la clásica tenía su propia ficha de cliente y de proveedor, más pobre (sin contactos,
    bancos, riesgo, condiciones de compra, tipo de acreedor…), y quien trabajaba en ella no veía la React.
  - *Ahora:*
    - «Editar», «+ Nuevo» y ⌘K abren la ficha React encima de la pantalla clásica, en un marco a pantalla
      completa (`/app/ficha/{cliente|proveedor}/{id|nuevo}`); con la lista en «Acreedores», el alta nace
      como acreedor;
    - la sesión pasa por `localStorage` y se restaura al cerrar; la ficha avisa por `postMessage`
      (guardada, cambio, cerrada, sin sesión) y la lista se refresca en su página y con sus filtros;
    - el servidor deja enmarcar solo desde el propio origen (`X-Frame-Options: SAMEORIGIN`,
      `Content-Security-Policy: frame-ancestors 'self'`; antes `DENY`);
    - fuera de la clásica: `modalCliente`, `modalProveedor` y sus ayudantes.
  - *Tests:* clásica `fichaReact.test.ts` (5); React `ficha-embebida.test.tsx` (8); integración
    `SeguridadEndpointsTests` (+1). Se quita la prueba clásica de la clave de retención en la ficha
    (la cubre `factura-proveedor.test.tsx`).
- **T6a · Bajas de cliente y proveedor.**
  - *Antes:* el dominio tenía `Desactivar` pero nada lo llamaba: no se podía dar de baja, reactivar ni
    eliminar un tercero; las listas no enseñaban los de baja y la ficha no decía cuándo se dio de alta.
  - *Ahora:*
    - API de baja, reactivación y borrado (`/clientes/{id}/baja|reactivar`, `DELETE /clientes/{id}`, y
      lo mismo en proveedores), con la fecha de baja guardada;
    - eliminar solo si no se ha usado en ninguna empresa del grupo (función SQL que recorre las
      empresas; mapa de columnas que referencian terceros con una prueba que obliga a mantenerlo); si se
      ha usado, 409 con el motivo y la baja como salida; al eliminar suelta su subcuenta sin apuntes;
    - de baja no admite documentos nuevos (venta, compra y gastos), pero lo ya pedido se sirve y factura;
    - ficha React con Dar de baja/Reactivar/Eliminar, marca con la fecha y Registro (alta, modificación,
      baja); listas React con «Incluir bajas»; clásica con el filtro Estado y la marca.
  - *Tests:* unitarios Terceros (+2); integración `BajasTercerosTests` (7); React
    `bajas-terceros.test.tsx` (12); clásica `bajasTerceros.test.ts` (3).
- **T6b · Bloqueos y avisos de tercero.**
  - *Antes:*
    - el bloqueo solo paraba el pedido de venta y el pedido de compra; facturas, albaranes, presupuestos,
      tickets, recepciones, gastos, pagos y remesas no lo miraban;
    - no había avisos, ni quién lo puso o lo levantó, ni forma de cambiarlo;
    - no había ninguna pantalla, y cualquiera con `cliente.gestionar` podía bloquear.
  - *Ahora:*
    - nivel **Bloqueo** (impide, 409) o **Aviso** (deja hacer y devuelve el motivo en `X-Avisos`);
    - procesos por grupo (ventas, compras, todo) u operación concreta (presupuestos, pedidos, albaranes,
      facturas, cobros, pedidos de compra, recepciones, facturas de compra, pagos);
    - los casos de uso de venta, compra, gastos y tesorería lo comprueban con `ControlBloqueosTercero`;
      los procesos por lotes (recurrentes, remesas, transferencias, confirming) omiten al bloqueado y
      dicen por qué;
    - quién lo puso, quién lo levantó y cuándo; cambiar con `PUT`; permiso nuevo `tercero.bloquear`;
    - pestaña Bloqueos en las fichas React y marca en su cabecera; marcas y filtro «Con bloqueo» en las
      listas React; marcas en las listas clásicas; avisos que no se cierran solos en React y en la clásica.
  - *Tests:*
    - unitarios Terceros (+23: 15 más en `BloqueoTerceroTests` y 8 en `ControlBloqueosTerceroTests`);
    - integración `BloqueoTerceroTests` (13, antes 3);
    - React `bloqueos-terceros.test.tsx` (12) y `api.test.ts` (+2);
    - clásica `bloqueosTerceros.test.ts` (5).
- **T6c1 · Condiciones por empresa, lado cobro.**
  - *Antes:*
    - las condiciones por empresa tenían un IBAN suelto, una cuenta contable suelta y un único día fijo;
    - la factura solo usaba la forma, los días y el día fijo, y nada más las consumía;
    - el modal clásico era la única pantalla.
  - *Ahora:*
    - **Modelo único.**
      - Campos: forma, días hasta el vencimiento, hasta tres días de pago del mes, cuenta del tercero (de su pestaña Bancos), banco propio y cuenta de gasto (proveedor, grupos 6 o 2).
      - La migración traslada los datos: el IBAN pasa a ser una cuenta del sujeto, sin duplicar la que ya tenía, y la cuenta contable pasa a ser su subcuenta si nadie más la usa.
      - `ICondicionesTerceros` en el Núcleo para los demás módulos.
    - **Factura.** Los vencimientos multiplazo se llevan a los días de pago; al contado no se mueven.
    - **Remesa SEPA y C19.**
      - Se cobra por la cuenta elegida y con su mandato.
      - Se abona en el banco propio elegido, que queda guardado en la remesa.
      - Quien se cobra por otro banco queda fuera, con el motivo.
      - Endpoint nuevo `/tesoreria/cuentas-bancarias/opciones`.
    - **Pantallas.**
      - Pestaña «Empresa» en las fichas React de cliente y proveedor, con las series de sus documentos.
      - `?pestana=empresa` para abrirla desde «Condiciones» en la clásica; el modal se ha retirado.
      - «Banco de abono» en Remesas, en React y en la clásica.
  - *Tests:*
    - unitarios Terceros `CondicionesTerceroTests` (13) y Facturación `VencimientoDiasPagoTests` (11);
    - integración:
      - `CondicionesTerceroEndpointsTests` (9);
      - `VencimientoDesdeCondicionesTests` (7);
      - `CondicionesRemesaTests` (4);
      - `CuentasBancariasEndpointsTests` (+2);
    - React `condiciones-empresa.test.tsx` (12), `tesoreria2` (+1) y `ficha-embebida` (+1);
    - clásica `condicionesEmpresa.test.ts` (5).
  - *Sigue:* T6c2, el lado pago (vencimientos de gastos, pagos con la cuenta y el banco propio, cuenta de gasto en el asiento).
- **T6c2a · Vencimientos de los gastos y cartera de pago.**
  - *Antes:*
    - un gasto no guardaba su forma de pago ni cuándo vencía; la forma solo servía para el pago automático;
    - las condiciones del proveedor en la empresa no se usaban en las compras;
    - la previsión ponía cada gasto entero en su fecha y contaba los **anulados** como pagos pendientes;
      las facturas entraban enteras en su último plazo;
    - Pagos y la remesa de pagos pedían el saldo de cada gasto (una petición por gasto) y no decían cuándo vencía.
  - *Ahora:*
    - **Plazos del gasto** (`VencimientoGasto`, `FormaPagoId`, `FechaVencimiento`): forma indicada →
      condiciones del proveedor en la empresa → habitual; días y días de pago del mes de las condiciones;
      «ya pagada» al contado. Mismo resolvedor que la factura (`PlazosPago.Resolver`, y `EmitirFactura` lo usa).
    - **Modificar** recalcula los plazos solo si cambian la fecha, el proveedor o la forma; al cambiar de
      proveedor sin elegir forma, toma la suya. Forma inexistente → 404.
    - **Cartera de pago** `GET /informes/cartera-pagos` (plazo a plazo, lo pagado salda los primeros, total
      vencido, `?proveedorId=`).
    - **Previsión** plazo a plazo para facturas y gastos; fuera anulados y pendientes de aprobación.
      Conciliación y riesgo del proveedor dejan de contar los gastos anulados.
    - **Pantallas.** React: «Vence» y forma de pago (alta, detalle con plazos, edición) en Gastos; Pagos es
      la cartera de pago por plazos; la remesa de pagos agrupa por gasto con su primer vencimiento. Clásica:
      «Vence» en Gastos y Pagos, plazos y forma en «Editar gasto».
    - Migración `VencimientosGasto` (plazo único en su fecha para los gastos ya registrados).
  - *Tests:*
    - unitarios Gastos `GastoVencimientosTests` (9), Organización `PlazosPagoTests` (8), Informes `CarteraPagosTests` (4);
    - integración `VencimientosGastoTests` (10);
    - React `gastos-vencimientos.test.tsx` (8) y `tesoreria2.test.tsx` (Pagos rehecho, +1 remesa de pagos);
      `factura-proveedor.test.tsx` ajustado (el PUT lleva la forma);
    - clásica `vencimientosGasto.test.ts` (3).
  - *Sigue:* T6c2b, pagos con la cuenta y el banco propio del proveedor, y la cuenta de gasto en el asiento.
- **T6c2b · Pagos con la cuenta y el banco propio del proveedor; cuenta de gasto en el asiento.**
  - *Antes:*
    - las transferencias y el confirming metían gastos **anulados** y **pendientes de aprobación**, y
      pagaban a proveedores con los pagos bloqueados si se marcaban;
    - siempre pagaban a la cuenta predeterminada del proveedor, aunque sus condiciones en la empresa
      fijaran otra, y desde el IBAN de los datos de cobro (con `NOTPROVIDED` como banco ordenante);
    - el banco propio del proveedor no contaba en los pagos;
    - la remesa de pagos no decía a qué cuenta se pagaba ni por qué algo no se podía pagar;
    - la cuenta de gasto de las condiciones no llegaba al asiento; además admitía 15 dígitos (el plan, 12)
      y cuentas que no existían, como la 625 que propone el tipo de acreedor «Aseguradora», que el plan
      básico no trae.
  - *Ahora:*
    - **Pagos** (`Pagos.cs`):
      - solo lo registrado y pendiente; el beneficiario es la cuenta de las condiciones o la predeterminada;
      - el **banco de cargo** es el elegido (`cuentaBancariaId`, activo de la empresa) o el IBAN de cobro;
        el ordenante lleva su BIC (escrito o deducido del IBAN) y la respuesta trae `ibanCargo`;
      - fuera, con el motivo, lo bloqueado y lo que se paga desde otro banco propio.
    - **`GET /tesoreria/pagos/pendientes`** (`CarteraPagable`): primer plazo pendiente, cuenta del proveedor,
      banco propio, pagable/transferible con su motivo; `?cuenta=` y `?hasta=`.
    - **Cuenta de gasto en el asiento**: gasto, gasto aprobado después y albarán de compra la mandan en
      `CuentaResultado`; el pendiente la guarda (migración `CuentaResultadoPendiente`) y manda sobre las
      reglas. Si no está en el plan, se da de alta al contabilizar: subcuenta de la que cuelga o cuenta del
      PGC de los grupos 2 y 6 (`PlanGeneralContable`, nombres oficiales) más la subcuenta.
    - **Validación**: las condiciones solo aceptan cuentas que existen o pueden darse de alta
      (`condiciones.cuenta_gasto_fuera_del_plan`) y de 3 a 12 dígitos. `GET /contabilidad/cuentas-gasto`
      para elegirlas.
    - **El contable** ve y cambia la cuenta de cada pendiente: `PUT /contabilidad/pendientes/{id}/cuenta`.
    - **Pantallas.**
      - React: Remesas → «Pagos a proveedores» con banco de cargo, «Vencen hasta», cuenta del proveedor y
        situación (pagos bloqueados, otro banco de cargo, sin cuenta SEPA); la pestaña Empresa de la ficha
        del proveedor ofrece las cuentas del plan y del PGC y explica las que se darán de alta.
      - Clásica: el panel de pagos de Remesas igual (banco de cargo, vencen hasta, fecha de pago, cuenta y
        estado); las acciones de la lista de Pagos pagan con el banco predeterminado y dicen qué quedó
        fuera; la columna «Cuenta» en «Pendientes de contabilizar».
  - *Tests:*
    - unitarios Contabilidad `CuentaResultadoTests` (22), Tesorería `CuentaCargoPagoTests` (3), Terceros
      `CondicionesTerceroTests` (+1);
    - integración `PagosCondicionesTests` (6) y `CuentaGastoAsientoTests` (8);
    - React `tesoreria2.test.tsx` (remesa de pagos rehecha: 2) y `condiciones-empresa.test.tsx` (12, ajustado);
    - clásica `pagosCondiciones.test.ts` (5).
  - *Sigue:* T7 (formas de pago, maestros auxiliares, comercial/zona/transportista/tipos/agricultor e
    informes de terceros).
- **T7a · Formas de pago completas.**
  - *Antes:*
    - la forma de pago solo tenía nombre, días, plazos iguales, día fijo y pago automático: ni código, ni
      medio (recibo, transferencia, confirming…), ni uso (cobros o pagos), ni fin de mes, ni porcentajes
      distintos por plazo («30 % a la firma y 70 % a 60»);
    - la factura no guardaba su forma de pago ni la imprimía, ni sus plazos;
    - cualquier forma valía para cualquier documento y las remesas y ficheros de pago no miraban el medio:
      una factura «por transferencia» entraba en la remesa de recibos y un gasto «por recibo domiciliado» o
      «pagaré» en las transferencias; el medio habitual del proveedor se guardaba y no se usaba;
    - el cobro automático entraba en la caja como «Contado» siempre;
    - la pantalla era un formulario plano sin prueba de lo que daba la forma.
  - *Ahora:*
    - **Modelo** (`FormaPago`): código único por empresa (autonumerado `01`, `02`…), medio, uso, fin de mes y
      tramos con porcentaje (2–36, suman 100), validados con su motivo; reactivar; `ResumenPlazos` los dice.
      Cálculo común en `CalendarioVencimientos` (tramos, fin de mes antes del día fijo) y `MediosPago`.
    - **API**: `?uso=cobros|pagos`, `?inactivas=true`, `GET /formas-pago/{id}`, `POST /formas-pago/simulacion`,
      409 por código repetido, `activo` en el PUT.
    - **Documentos**: factura con `FormaPagoId`/`FormaPagoNombre` y sus vencimientos en el DTO y en el PDF;
      vence con el último plazo; rectificativa hereda la forma; ticket y gasto igual. Una forma de otro uso
      → 400 `forma_pago.uso_incompatible` (indicada) o se ignora (de la ficha); las condiciones del tercero no
      la admiten (`condiciones.forma_pago_uso`).
    - **Tesorería**: la remesa de recibos deja fuera lo que se cobra por otro medio; transferencias y
      confirming solo pagan lo de su medio (forma del gasto o habitual del proveedor); el cobro o pago
      automático lleva el medio como método (cierre de caja por medio).
    - **Pantallas**: React «Formas de pago» (lista con filtro de uso e inactivas; ficha Datos/Vencimientos
      con editor de porcentajes y prueba de vencimientos en vivo), también en `/app/ficha/forma-pago/…`
      para la clásica (Ajustes → Formas de pago, su diálogo retirado); desplegables por uso en factura,
      gasto y fichas; remesas dicen «Se cobra por…», «Se paga por…», «Por confirming», «Por transferencia».
      El medio habitual del proveedor suma Cheque y Compensación.
    - **Demo**: 8 formas (efectivo, transferencia 30, recibo 30, recibo 30/60/90, anticipo 30 % + 70 % a 60,
      tarjeta, confirming 90, pagaré 60 fin de mes) asignadas a clientes y proveedores.
    - Migraciones `FormaPagoCompleta` (códigos y medio deducido del nombre para las existentes) y
      `FacturaFormaPago`.
  - *Tests:*
    - unitarios Organización `FormaPagoCompletaTests` (20);
    - integración `FormasPagoCompletasTests` (8);
    - React `formas-pago.test.tsx` (10) y `remesas-medios.test.tsx` (2); ajustados los que piden `/formas-pago`;
    - clásica `formasPago.test.ts` (3).
  - *Sigue:* T7b, comercial completo.
- **T7b1 · Comercial completo: ficha, comisiones particulares congeladas por línea e informe.**
  - *Antes:*
    - el comercial era nombre, email, % y activo; nombre único (dos «Juan García» imposibles), sin código, sin
      NIF ni sujeto, sin domicilio, sin distinguir vendedor de agente externo, sin jefe de ventas;
    - un único % por comercial: ni por cliente ni por familia de artículos;
    - la comisión se recalculaba siempre con el % de hoy: cambiar el % reescribía las comisiones pasadas;
    - borrar un comercial en uso dejaba clientes y facturas apuntando a nada; no había baja;
    - no había forma de ver ni traspasar los clientes de un comercial;
    - la pantalla era un diálogo plano de la clásica.
  - *Ahora:*
    - **Modelo** (`Comercial`, rol del sujeto): código único por grupo (12, parámetro `comercial`), NIF,
      clase Vendedor/Agente, responsable (sin ciclos), domicilio, observaciones, acreedor del agente (solo
      acreedores, solo agentes), baja/reactivar con fecha; comisiones particulares cliente/familia/ambas con
      `ComisionPara` (gana la más concreta; familia más cercana por la jerarquía).
    - **Facturación**: `LineaFactura.PorcentajeComision` fijado al emitir (`ComisionesFactura`), factura
      `ComisionCongelada`; la rectificativa conserva el % del original por artículo; comercial de baja omitido
      si viene del cliente y rechazado si se elige (factura y pedido). Tickets sin congelar.
    - **Informe** de comisiones: por línea en las congeladas y con el % general en las antiguas; añade código,
      clase, responsable y % medio; no cuenta anuladas ni rectificadas.
    - **API**: `GET /comerciales/{id}`, `siguiente-codigo`, `baja`, `reactivar`, `clientes`,
      `traspasar-clientes`; `DELETE` 200 o 409 `en_uso` (comprobador de uso); 409 `codigo_repetido`.
    - **Pantallas**: React «Comerciales» (lista con clase, NIF, depende de, comisión y nº de clientes; ficha
      Datos · Contacto · Personas · Comisiones · Clientes · Notas, con crear o usar la ficha de acreedor del
      agente), en `/app/ficha/comercial/…` para la clásica (su diálogo retirado); tabla de comisiones con
      código, clase, depende de y % medio en la clásica y en React.
    - **Demo**: familias (Servicios profesionales › Consultoría y Diseño; Formación) con sus artículos; jefa de
      ventas, vendedor que depende de ella (Diseño 6 %) y agente con su acreedor comisionista (Formación 8 %,
      Talleres Ebro 3 %); clientes con su comercial y facturas con artículo, así que salen las comisiones por línea.
    - Migraciones `ComercialCompleto` (relleno: código por antigüedad, sujeto propio y baja con fecha a los
      inactivos) y `FacturaComisionLinea`. Probadas sobre una base con comerciales antiguos.
  - *Tests:*
    - unitarios Terceros `ComercialTests` (22) y Facturación `ComisionFacturaTests` (3);
    - integración `ComercialesCompletosTests` (7) y `ComercialesEndpointsTests` (6, ajustados: nombre repetido
      permitido y `DELETE` 200);
    - React `comerciales.test.tsx` (11) y clásica `comerciales.test.ts` (2).
  - *Hallazgo pendiente:* las líneas de factura, albarán, pedido y presupuesto no guardan su orden y vuelven
    desordenadas al releerlas de la base (incremento aparte).
  - *Sigue:* T7b2, liquidaciones de comisiones.
- **T7b2 · Liquidaciones de comisiones.**
  - *Antes:*
    - el informe decía cuánto había generado cada comercial, pero no había forma de pagárselo: nada impedía
      pagar dos veces la misma factura ni regularizar una factura anulada o rectificada después de pagarla;
    - todo se ganaba al facturar: un agente que cobra cuando el cliente paga no tenía cómo;
    - la factura del agente se registraba a mano como un gasto suelto, sin relación con lo liquidado;
    - no había impreso de liquidación.
  - *Ahora:*
    - **Devengo** por comercial (`AlFacturar` / `AlCobrar`); al cobrar, en proporción a lo cobrado de cada
      factura hasta el final del periodo (Tesorería da lo cobrado hasta una fecha).
    - **Cálculo** puro (`CalculoComisiones`): lo ganado menos lo ya liquidado por factura; las anuladas o
      rectificadas después restan en la siguiente; abonos con su comisión entera; el dueño de una factura es
      a quien se le liquidó.
    - **Liquidación** `LC-ejercicio-nnnnn` que congela comercial, periodo, devengo y líneas por factura;
      **factura del agente** como gasto a su ficha de acreedor con IVA e IRPF de la ficha (al liquidar o
      después; se libera si el gasto se anula); **anular** con motivo, que anula el gasto y devuelve lo
      liquidado a pendiente; **impreso** PDF.
    - **API** `/comisiones/pendiente` y `/comisiones/liquidaciones` (detalle, pdf, factura-agente, anular);
      comercial con liquidaciones en uso.
    - **Pantallas**: React «Comisiones» (pendiente por comercial y liquidaciones) y pestaña
      **Liquidaciones** en la ficha del comercial; selector «Devengo de la comisión» en Datos; en la clásica, botón
      «Liquidar» por comercial en el análisis de comisiones.
    - **Demo**: el agente gana al cobrar; liquidaciones del 1.er trimestre al vendedor y al agente (con su
      factura como gasto); lo demás queda pendiente.
    - Migraciones `ComercialDevengo` y `LiquidacionesComisiones` (RLS por empresa).
  - *Tests:*
    - unitarios Facturación `CalculoComisionesTests` (9) y `LiquidacionComisionesTests` (11); Terceros
      `ComercialTests` (+2);
    - integración `LiquidacionesComisionesTests` (6);
    - React `comisiones.test.tsx` (8) y clásica `comerciales.test.ts` (botón Liquidar).
  - *Sigue:* T7c, zona y transportista.
- **UI-1a · Aspecto común (estilo B «Puesto de mando»).** A petición del usuario se adelanta la interfaz
  a T7c, en tres entregas: UI-1a aspecto común, UI-1b estructura de React, UI-1c listas.
  - *Antes:*
    - fuentes Inter y Space Grotesk descargadas de Google (sin internet, la clásica salía con la del sistema);
    - paleta verde/cian, botones con degradado y esquinas muy redondeadas;
    - frases de ejemplo y explicaciones grises dentro de los campos («Buscar por código, nombre, NIF o
      población», «Ej. La Alacena de María Alcázar», «Opcional», «p. ej. 700000»…) y paréntesis grises en
      las etiquetas («(opcional)», «(si difiere)», «(punto de reposición)»…).
  - *Ahora:*
    - **Lato incluida en la aplicación**: React la empaqueta (`@fontsource/lato`) y la clásica la carga de
      `/fuentes.css` y `/fonts/*.woff2`, que genera `npm run sync:tokens` (licencia OFL en
      `wwwroot/fonts/LICENSE-Lato.txt`). No depende de internet.
    - **Paleta B** en `tokens.css` (compartido): marino `#0f1a2a` en el carril, ámbar `#f2a93b` en el botón
      principal, azul `#1d55c0` para enlaces y texto de acento (`--accent-ink`), rojo y verde sobrios, radio
      4 px. La clásica estrena la paleta «Puesto de mando» como predeterminada (Ajustes → Apariencia conserva
      las demás) y el logo nuevo (C doble marino sobre ámbar), también como icono de la pestaña.
    - **Sin frases dentro de los campos**, en las dos interfaces: solo queda el valor que toma el campo si se
      deja vacío (código siguiente, valor heredado o por defecto, «Sin límite», «Automático»…), la palabra
      «Buscar» o «Filtrar» en los buscadores y el nombre corto del campo en los editores de filas sin
      etiqueta propia. Los editores de filas (asiento, mercancías de la carta de porte) llevan cabecera de
      columnas. Fuera «(opcional)» de las etiquetas; lo que era información útil pasa al icono «i».
    - Fuera los párrafos grises de relleno bajo los títulos (Login, Cartas de porte, Tipos de IVA,
      Actividades, Implantación, Parámetros, Informes).
    - React: tabla de listas (`DataTable`) con cabecera en banda gris, filas compactas y resalte al pasar;
      carril lateral oscuro con el logo (la estructura por áreas llega en UI-1b).
  - *Tests:* `politicaCampos.test.ts` (4): recorre todas las pantallas React y la clásica y falla si aparece
    un texto de campo fuera de la lista permitida, un ejemplo («Ej.», «p. ej.»), «(opcional)» en una
    etiqueta o un paréntesis gris. Suite React y clásica completa en verde (409).
  - *Sigue:* UI-1b, estructura de React.
- **UI-1b · Estructura de React (marco estilo B y fichas a página completa).**
  - *Antes:* una barra lateral con 60 pantallas seguidas; una sola pantalla a la vista (al cambiar se
    perdía lo que había: filtros, una ficha a medio editar); las fichas eran un diálogo encima de la lista,
    sin dirección propia (no se podía enlazar ni volver con «atrás»).
  - *Ahora:*
    - **Marco por áreas**: carril oscuro de 72 px (Inicio, Ventas, Compras, Almacén, Tesorería,
      Contabilidad, Impuestos, Informes, Maestros y, abajo, Ajustes) y submenú del área con sus pantallas en
      grupos (Documentos, Maestros, Análisis…). Mapa en `frontend/src/lib/navegacion.ts`.
    - **Pestañas de trabajo vivas**: cada pantalla abierta es una pestaña arriba y sigue montada al pasar a
      otra (la lista con sus filtros, la ficha a medio editar, el informe con su periodo están igual al
      volver). La lista y sus fichas comparten pestaña, que lleva el nombre de la ficha abierta. Hasta 10;
      se recuerdan en la sesión del navegador. Volver a una pantalla por el menú recupera su ficha abierta.
    - **Ir a… (Ctrl K)**: pantallas (sin tildes ni mayúsculas), altas directas (nuevo cliente, proveedor,
      acreedor, comercial, forma de pago, agricultor) y fichas de clientes, proveedores y comerciales por
      nombre, código o NIF.
    - **Barra de estado**: empresa, ejercicio, modalidad de facturación (No VERI*FACTU / VERI*FACTU / SII)
      y conexión. Avisos sin leer en la barra superior.
    - **Fichas a página completa con dirección propia** (clientes, proveedores, acreedores, comerciales,
      formas de pago y agricultores): `/clientes/{id}`, `/clientes/nuevo`; enlace directo a una pestaña con
      `?pestana=bancos` (comerciales: `?pestana=liquidaciones&desde=…&hasta=…`). Cabecera fija con nombre,
      anterior/siguiente por las filas que se ven en la lista («2 de 5»), acciones del registro, Cancelar y
      Guardar (**Ctrl S**); pestañas de la ficha en columna a la izquierda (flechas arriba/abajo). Escape ya
      no cierra la ficha (se perdían cambios por un descuido). Comisiones abre la del comercial en su propia
      pantalla. Un id que no existe vuelve a la lista con el motivo.
    - «Modelos oficiales» (Impuestos) abre Informes en el primero de Fiscal · AEAT (`?categoria=fiscal`;
      también `?informe=modelo-303`).
    - Móvil: carril estrecho, submenú desplegable, pestañas de la ficha en fila.
  - *Tests:* `components/shell.test.tsx` (13: áreas y submenú, dirección desconocida, barra de estado,
    Ctrl K a pantalla/alta/ficha, pestañas que conservan la pantalla y cierre, ficha con dirección,
    enlace directo a pestaña, id inexistente, anterior/siguiente, volver por el menú); fichas de terceros
    (página completa, anterior/siguiente, Ctrl S) e informes (`?categoria`, `?informe`). Suite React
    completa en verde (426) y clásica sin cambios.
  - *Sigue:* UI-1c, listas (filtros por columna, orden, suma de lo visible y vista rápida).
- **UI-1c1 · Listas: orden, filtros por columna, totales, exportación y teclado.**
  - *Antes:* las 41 listas React eran una tabla fija en el orden del servidor; sin filtros por columna,
    sin recuento, sin totales y sin exportar (salvo el buscador general de algunas pantallas).
  - *Ahora (tabla común `components/DataTable.tsx`, lógica pura en `lib/tabla.ts`):*
    - **Orden** al pulsar la cabecera: de menor a mayor, de mayor a menor y como llega (`aria-sort`).
      Importes como números, fechas como fechas, textos sin tildes ni mayúsculas y con los números en su
      orden natural (F-9 antes que F-10); los vacíos, siempre al final.
    - **Fila de filtros** («Filtrar»): texto que contiene; importes con `> 1000`, `<= 0`, `<> 0`,
      `100..500`; fechas por día, mes (`03/2026`) o año, con las mismas comparaciones y rangos;
      desplegable con los valores que hay en las columnas de estado, situación, tipo, clase, medio o uso.
      Lo que no se entiende se marca en rojo y no filtra. Al recoger la fila se quitan los filtros;
      «Quitar filtros» los borra sin recogerla.
    - **Recuento** («12 facturas», «4 de 12 facturas») y **totales del pie** sobre lo que se ve: total en
      facturas, presupuestos, pedidos de venta y compra, facturas recurrentes; base y total en gastos;
      pendiente en cobros y pagos; base en el buzón de facturas; adeudos y total en remesas; saldo de
      cuentas bancarias; capital, cuota y pendiente en financiación; adquisición, amortizado y valor neto
      en inmovilizado; presupuesto, coste y desviación en proyectos; bultos y peso en cartas de porte;
      superficie de las fincas.
    - **Exportar** a CSV lo que se ve, en su orden (separador «;», coma decimal y fechas dd/mm/aaaa para
      Excel en español; sin las columnas de botones).
    - **Teclado**: la lista es una sola parada de tabulador; ↑ ↓ Inicio Fin Re Pág/Av Pág recorren las
      filas e Intro abre.
    - Artículos avisa cuando la búsqueda trae solo los primeros 200 de más.
    - En clientes, proveedores, acreedores, comerciales, formas de pago y agricultores el orden y los
      filtros **se conservan al abrir una ficha y volver**, y anterior/siguiente de la ficha recorre las
      filas en el orden y con los filtros que se ven.
    - Preparada la **vista rápida** (panel lateral con el resumen de la fila, que sigue a las flechas;
      Escape la cierra; doble clic, Intro o «Abrir ficha» abren la ficha), que estrenan clientes y
      proveedores en UI-1c2.
  - *Tests:* `lib/tabla.test.tsx` (14: texto de una celda, números y fechas en español, orden, gramática
    de los filtros, CSV y recuento), `DataTable.test.tsx` (10: orden en los tres sentidos, filtros de
    texto, importe, fecha y estado con recuento y totales, filtro no válido, exportación, teclado, vista
    rápida, `useTabla`, sin herramientas), facturas (totales tras filtrar por estado y fecha) y fichas de
    terceros (orden y filtros que marcan anterior/siguiente y se conservan). Suite React en verde (450).
  - *Sigue:* UI-1c2, vista rápida de clientes (contacto, riesgo, ventas del ejercicio y últimas
    facturas) y de proveedores.
- **UI-1c2 · Vista rápida de clientes y proveedores, y ventas/compras del año en sus listas.**
  - *Antes:* para ver el teléfono, lo que debe o lo que ha comprado un cliente había que abrir su ficha (y
    las ventas, en un informe aparte); la lista no decía cuánto se vende a cada uno.
  - *Ahora:*
    - **Servidor** (`ConsultarActividadTerceros`): `GET /clientes/actividad` y `/proveedores/actividad`
      (ventas o compras del ejercicio por tercero frente al anterior hasta el mismo día y completo) y
      `GET /clientes/{id}/actividad` y `/proveedores/{id}/actividad` (además variación en %, pendiente de
      cobro o pago de cualquier ejercicio y las 5 últimas facturas). Permisos `factura.leer` y `gasto.leer`.
    - **Listas**: columna «Ventas 2026» en clientes y «Compras 2026» en proveedores y acreedores (base
      imponible; al pasar el ratón, el mismo periodo y todo el año anterior), con orden, filtro y total.
    - **Vista rápida**: el clic en un cliente o proveedor abre a la derecha su resumen sin salir de la
      lista —bloqueos vigentes con motivo, contacto con enlaces de llamada y correo, ventas o compras del
      año con la variación, pendiente, riesgo, condiciones, fiscal del proveedor y últimas facturas—; las
      flechas lo llevan a la fila siguiente, Escape lo cierra y el doble clic, Intro o «Abrir ficha» abren
      la ficha. Mientras está abierto, la tabla quita las columnas que ya cuenta el panel (nombre
      comercial, población, recargo, IRPF). En pantallas estrechas el clic abre la ficha directamente.
  - *Tests:* `ActividadTercerosTests` (5) y `ActividadTercerosEndpointsTests` (2); React
    `vista-rapida-terceros.test.tsx` (7: columna con orden, filtro y total; vista con contacto, ventas,
    pendiente, riesgo, condiciones y últimas facturas; flechas, aviso vigente, Escape y «Abrir ficha»;
    sin sujeto ni permiso de facturas y maestros leídos una vez; pantalla estrecha; proveedor y acreedor).
    Las pruebas que abrían una ficha con un clic en la fila ahora usan doble clic. Suites en verde: .NET
    (942 de integración) y React (457).
  - *Sigue:* T7c, zonas (dirección de envío, ruta y transportista por zona) y transportistas.
- **T7c1 · Zonas y rutas de reparto.**
  - *Antes:*
    - una zona tenía un solo día de reparto, sin transportista ni instrucciones;
    - solo la ficha del cliente tenía zona: una nave o almacén de entrega no podía ir en otra ruta;
    - los documentos de venta no proponían transportista salvo el habitual;
    - se podía borrar una zona asignada a clientes; modal clásico sin pestañas.
  - *Ahora:*
    - **Dominio**: varios días de reparto (máscara), próximo reparto, días en texto, transportista de la
      ruta e instrucciones; zona en cada **dirección de envío** del sujeto.
    - **Propuesta de transportista** en factura y pedido de venta: habitual → el de la zona de la ficha →
      el de la zona de sus direcciones de envío, saltando zonas y transportistas de baja.
    - **Uso**: una zona usada no se elimina (409 con cuántos clientes y direcciones), se desactiva.
    - **API** `GET /zonas-reparto/{id}` y `/{id}/clientes`; lista con días, próximo reparto, transportista
      y uso.
    - **Pantallas**: React lista y ficha con pestañas (Datos, Instrucciones, Clientes); zona en las
      direcciones de envío de la ficha del cliente; zona y transportista en la vista rápida; la clásica
      abre la ficha React.
    - **Demo**: dos transportistas y tres rutas (L-X-V, M-J y recogida), tres clientes en ruta y una nave
      de envío en otra ruta.
    - Migración `ZonasRutasReparto` (convierte el día anterior en la máscara).
  - *Tests:* unitarios `ZonaRepartoTests` (13); integración `ZonasRepartoEndpointsTests` (10: días,
    transportista, uso y borrado, direcciones, lista de clientes, propuesta en factura y pedido); React
    `zonas-reparto.test.tsx` (9) y `ContactoSujeto.test.ts` (+1).
  - *Sigue:* T7c2, transportistas completos (sujeto, acreedor de portes, vehículos, conductores, ficha y
    carta de porte).
- **T7c2a · Transportistas completos.**
  - *Antes:*
    - el transportista era nombre, código, NIF, teléfono y email, sin clase, domicilio ni autorización;
    - sin sujeto: el mismo NIF que su ficha de acreedor no compartía contacto ni bancos;
    - sin vehículos ni conductores: la carta de porte se rellenaba a mano;
    - se podía borrar aunque lo usaran clientes, rutas o documentos, y uno de baja se seguía poniendo en
      documentos nuevos; modal clásico sin pestañas.
  - *Ahora:*
    - **Dominio**: código correlativo único, clase (agencia, carretera, medios propios), autorización de
      transporte, teléfono y email de tráfico, domicilio, **acreedor de portes** (ha de ser acreedor; no con
      medios propios), rol del **sujeto** por NIF; **vehículos** (matrícula normalizada, clase, marca, tara,
      MMA y carga útil, frigorífico, en uso) y **conductores** (DNI/NIE validado, teléfono, permisos).
    - **Uso y traspaso**: rutas que cubre y clientes y proveedores que lo tienen como habitual; pasar todo a
      otro o a ninguno.
    - **Bajas**: eliminar solo si nadie lo usa (409 con dónde); de baja no se propone ni se omite como habitual
      del proveedor, y se rechaza en factura, pedido de venta, pedido de compra y en el albarán con otro que el
      del pedido (lo ya pedido se sirve y factura).
    - **API** `GET /transportistas/{id}`, `/siguiente-codigo`, `/{id}/uso`, `/{id}/traspasar`, `/baja`,
      `/reactivar`; PUT parcial.
    - **Pantallas**: React lista (filtro por clase, búsqueda por matrícula) y ficha con pestañas (Datos,
      Contacto, Personas, Vehículos, Conductores, Rutas y clientes, Notas); la clásica lista y abre la ficha.
    - **Demo**: transportista por carretera con acreedor de portes, flota frigorífica y dos conductores; una
      agencia; reparto con medios propios.
    - Migración `TransportistaCompleto` con relleno (códigos, sujetos por NIF, fecha de baja).
  - *Tests:* unitarios `TransportistaTests` (17); integración `TransportistasEndpointsTests` (9); React
    `transportistas.test.tsx` (10), `ficha-embebida.test.tsx` (+1) y `terceros.test.tsx`.
  - *Sigue:* T7c2b, carta de porte con transportista, vehículo, remolque y conductor elegidos de la ficha, y su
    PDF.
- **T7c2b · Carta de porte como documento de control.**
  - *Antes:*
    - la carta llevaba transportista, NIF y matrícula escritos a mano;
    - no tenía domicilio del cargador, semirremolque, conductor, fecha de entrega, portes, temperatura ni
      embalaje;
    - no se podía corregir ni anular;
    - el PDF no era el documento de control de la Orden FOM/2861/2012;
    - la pantalla era un modal plano y el PDF se abría con un enlace sin sesión.
  - *Ahora:*
    - **Dominio**:
      - cargador con NIF y domicilio; destinatario con domicilio; modalidad (carretera, agencia, medios
        propios);
      - transportista con NIF, domicilio y autorización;
      - vehículo y semirremolque con su descripción y aviso de tractora sin semirremolque; conductor con
        DNI/NIE validado;
      - fecha de carga y de entrega, portes y temperatura;
      - mercancías en orden con lote y embalaje;
      - estado emitida o anulada con motivo;
      - **datos pendientes** del documento de control, que avisan pero no bloquean.
    - **Del maestro**:
      - el transportista (de baja no, en una carta nueva o al cambiarlo), su vehículo, su remolque y su
        conductor se eligen por id, con sus reglas: del mismo transportista, en uso y de la clase correcta;
      - una matrícula escrita de la flota toma su descripción;
      - se propone el habitual del cliente o de su ruta;
      - el destino es la dirección de envío y los portes, los del cliente;
      - la carta guarda una copia de todo y la conserva al corregirse.
    - **API**: `PUT /cartas-porte/{id}` parcial y `POST /cartas-porte/{id}/anular`. Un transportista con
      cartas no se puede eliminar.
    - **PDF**: documento de control con cargador, destinatario y transportista efectivo; vehículo,
      semirremolque y conductor; fechas y condiciones; mercancías con lote y embalaje; firmas; aviso de
      datos pendientes o marca ANULADA.
    - **Pantalla React**:
      - lista a página completa con filtro (todas, con datos pendientes, anuladas), matrículas, sumas y
        estado del documento de control;
      - ficha con pestañas (Datos, Transporte, Mercancías, Notas) que elige vehículo, remolque y conductor
        de la flota, imprime con la sesión, anula con motivo y abre las anuladas de solo lectura.
    - **Baja**: el aviso del transportista vuelve a incluir las cartas de porte.
    - **Demo**: cuatro cartas, una de cada caso:
      - completa con la tractora, el semirremolque y el conductor de TBA;
      - por agencia;
      - con datos pendientes;
      - anulada.
    - Migración `CartaPorteDocumentoControl`, que rellena la fecha de modificación y el orden de las
      líneas.
  - *Tests:* unitarios `CartaPorteTests` (33) y `TransportistaTests` (+1); integración
    `CartaPorteEndpointsTests` (16); React `cartas-porte.test.tsx` (9).
  - *Pendiente para Ventas:* rellenar la carta desde un albarán (líneas, lotes y transportista).
  - *Sigue:* T7d, tipos de cliente y proveedor, ficha del agricultor y REAGP/autofactura.
- **T7d1 · Tipos de cliente/proveedor.**
  - *Antes:*
    - el maestro solo tenía nombre, ámbito y activo; recortaba en silencio un nombre largo;
    - renombrar un tipo dejaba a sus clientes, proveedores, reglas de contabilización, cargos por defecto
      y documentos pendientes con un nombre que ya no existía, y las reglas dejaban de casar;
    - se podía borrar un tipo en uso;
    - desactivar un tipo impedía guardar la ficha de quien ya lo llevaba;
    - las reglas y los cargos aceptaban cualquier texto como tipo;
    - la pantalla era un modal plano de la interfaz clásica.
  - *Ahora:*
    - **Dominio**: código (único, sin espacios), nombre validado sin recortes, criterio de uso, fechas de
      registro.
    - **Renombrado propagado** en la misma transacción a clientes, proveedores y, en todas las empresas del
      grupo, a reglas, cargos y documentos pendientes (función SQL `alxor_renombrar_tipo_tercero`).
    - **Uso**: cuántos clientes y proveedores lo llevan y qué reglas y cargos lo usan por empresa
      (`alxor_uso_tipo_tercero`). Borrar en uso da 409 con el detalle; el ámbito no puede dejar fuera a
      quien lo lleva.
    - **Traspaso** de sus clientes y proveedores a otro tipo o a ninguno.
    - **Validación común** del tipo en cliente, proveedor, regla (ventas = clientes, compras =
      proveedores) y cargo por defecto, con el nombre canónico del maestro y sin bloquear a quien ya
      lleva uno desactivado o antiguo. Contabilidad y Facturación usan el puerto `IConsultaTiposTercero`.
    - **API**: `GET /tipos-tercero/{id}`, `/uso`, `POST /traspasar`, PUT parcial.
    - **Pantallas**: React lista a página completa y ficha con pestañas (Datos, Uso); la clásica lista con
      código y uso, abre la ficha React, y la regla de contabilización elige el tipo de un desplegable.
    - **Demo**: siete tipos (uno para clientes y proveedores, uno desactivado) asignados a los terceros de
      la demo y una regla de compras por tipo.
    - Migraciones `TipoTerceroCodigo` (Terceros) y `FuncionesTipoTercero` (Organización).
  - *Tests:* unitarios `CategoriaTerceroTests` (26); integración `TiposTerceroEndpointsTests` (+7),
    `TipoTerceroValidacionTests` (+1) y `CargosDefectoTests` (+1); React `tipos-tercero.test.tsx` (10) e
    `interfazClasica.test.ts` (+1).
  - *Sigue:* T7d2, ficha completa del agricultor.
- **T7d2 · Agricultor completo.**
  - *Antes:*
    - la ficha solo tenía identificación, IRPF y socio (número y alta);
    - no tenía régimen de IVA: no distinguía al agricultor del REAGP del que repercute IVA, ni sabía qué
      compensación le toca;
    - la retención no llevaba clave;
    - no había baja como socio, notas ni fecha de baja;
    - y lo que se le compraba iba por una ficha de proveedor suelta, con su propia parte fiscal, que podía
      contradecir la del agricultor.
    - Además, guardar un agricultor desactivado lo dejaba desactivado aunque se marcase «Activo», y
      borrarlo no comprobaba si estaba en uso.
  - *Ahora:*
    - **Régimen** REAGP o general, propuesto por el NIF y el territorio (sociedades, cooperativas, SAT,
      Canarias, Ceuta y Melilla no caben en el REAGP).
    - **Impuesto** del catálogo de la empresa según el régimen (compensación 12 % o 10,5 %; IVA 4 % o
      10 %), comprobado con el puerto `IConsultaUsoIva`.
    - **Retención** con clave H01–H04 del 190.
    - **Autofacturación** desde una fecha, en régimen general.
    - **Socio**: baja como socio, además de número y alta.
    - **Notas** internas.
    - **Bajas** como el resto de terceros: dar de baja con fecha, reactivar, y eliminar solo si no está
      en uso.
    - **Ficha de proveedor con la que se le compra**: la de su NIF, una a elegir si tiene varias, o una
      nueva creada con sus datos. Mientras están enlazados, la parte fiscal del proveedor la lleva el
      agricultor y en el proveedor da 409, también al abrirlo desde la lista. Esa ficha de proveedor no
      se puede eliminar mientras se le compra con ella.
    - **Pantallas**: React con lista y ficha con pestañas (Datos, Socio, Fiscal, Contacto, Personas,
      Direcciones, Bancos, Notas); la ficha del proveedor bloquea su parte fiscal; la interfaz clásica
      abre la ficha React y retira su modal plano.
    - **Demo**: tres agricultores:
      - un socio en el REAGP al que se le compra con su ficha de proveedor;
      - una SAT socia en régimen general con autofacturación, a la que se le crea su ficha de proveedor;
      - un ganadero al 10,5 % con retención H03.
    - Migración `AgricultorCompleto`, que rellena régimen, impuesto, clave y fecha de baja de las bases en
      uso.
  - *Tests:* unitarios `AgricultorTests` y `ProveedorDeAgricultorTests` (28); integración
    `AgricultoresEndpointsTests` (13); React `agricultores.test.tsx` (10).
  - *Sigue:* T7d3, el recibo de compensación del REAGP (autofactura con serie y PDF) y sus efectos en el
    303, el SII y los modelos 111 y 190.
- **T7d3a · Recibo de compensación del REAGP y autofactura.** (T7d3 se parte en dos: T7d3a, el documento;
  T7d3b, sus efectos fiscales.)
  - *Antes:*
    - la compra al agricultor del REAGP se registraba como un gasto con un «nº de factura» que tecleaba el
      usuario, sin numeración de la empresa, sin impreso y sin constancia de la firma del titular, que es lo
      que permite deducir la compensación;
    - la autofacturación era solo una fecha en la ficha del agricultor: nada la usaba;
    - la ficha de proveedor creada desde el agricultor no llevaba su domicilio.
  - *Ahora:*
    - **Documento expedido por la empresa** (`Gasto.DocumentoExpedido`): recibo de compensación al agricultor
      del REAGP y autofactura al de régimen general con acuerdo vigente en la fecha de la compra.
    - **Numeración con serie** (`TipoDocumento.ReciboCompensacion` y `Autofactura`), asignable por proveedor o
      empresa en *Series* y en las condiciones del proveedor; sin asignar, `RC` y `AF`.
    - **Validaciones**: sin nº tecleado, con NIF y domicilio del titular, el recibo solo con compensación.
    - **Fijo** el nº, el proveedor y la fecha; se corrigen el concepto y el **lugar de la operación**.
    - **Firma** del titular o conformidad del proveedor con su fecha, anotada y quitada desde el gasto.
    - **Impreso** con original y duplicado (QuestPDF) y el texto legal; marca ANULADO.
    - **Búsqueda** por documento y pendientes de firma; referencia contable «Recibo …»/«Autofra. …».
    - **Pantallas**: Gastos React (alta, lista con filtro, detalle con firma e impreso, edición bloqueada),
      pestaña *Recibos*/*Compras* en la ficha del agricultor, tipos nuevos en *Series* y en las condiciones del
      proveedor, y la clásica (lista, alta y «Editar gasto»).
    - La firma y el impreso solo actúan sobre gastos de la empresa activa.
    - **Domicilio** del agricultor copiado a su ficha de proveedor si no tenía.
    - **Demo**: el recibo `RC{año}/000001` del socio, firmado, y la autofactura `AF{año}/000001` de la SAT,
      pendiente de conformidad.
    - Migración `DocumentoExpedidoEnGasto`.
  - *Tests:* unitarios `GastoDocumentoExpedidoTests` (21) y `ProveedorDeAgricultorTests` (+2); integración
    `DocumentosCompraEndpointsTests` (9); React `documentos-compra.test.tsx` (10) y `agricultores.test.tsx` (+3).
  - *Sigue:* T7d3b, efectos fiscales: 303 casilla 42, 390 casillas 60 y 61, SII de recibidas F6 con clave 02 y
    los importes de la compensación, libro de recibidas, y comprobar las claves H en el 111 y el 190.
- **T7d3b · Efectos fiscales del REAGP y subclaves H del 190.**
  - *Antes:*
    - la compensación pagada al agricultor se sumaba al IVA soportado: el 303 y el 390 no tenían las casillas 42,
      60 y 61, y el libro de recibidas la daba como cuota de IVA;
    - el SII de recibidas enviaba el recibo como factura F1 con tipo y cuota de IVA;
    - el libro de recibidas no decía qué documento era (factura, recibo, autofactura);
    - las subclaves H estaban corridas una posición: el agricultor salía en el 190 con la subclave H02
      (porcino y avicultura) en vez de H01, y el transportista en módulos con H01 en vez de H04.
  - *Ahora:*
    - **Qué es compensación** (`CompensacionesReagp`): el gasto con recibo o, antes del recibo, el de un tipo de
      IVA de clase *compensación agraria* del catálogo (puerto `IConsultaUsoIva.CodigosAsync`).
    - **303**: casilla 42 y base de esas compras, fuera del IVA deducible; total a deducir. **390**: casillas 60 y
      61. CSV de ambos con sus filas.
    - **Libro de recibidas**: tipo de documento, % de IVA o compensación, cuota 0 y columna de la compensación con
      su total; pantalla y CSV.
    - **SII de recibidas**: F6 con clave 02, `BaseImponible`, `PorcentCompensacionREAGYP` e
      `ImporteCompensacionREAGYP`; el recibo con la empresa como emisor (a confirmar con la AEAT).
    - **111 y 190**: subclaves H01–H04 del diseño de registro de la AEAT (H01 agrícola o ganadera, H02 porcino y
      avicultura, H03 forestal, H04 módulos); migración `SubclavesHDel190` en proveedores, agricultores y gastos;
      la ficha del agricultor propone H01. La retención se calcula sobre el precio, sin la compensación.
    - **Pantallas**: React (303, 390 y libro de recibidas con sus columnas; los porcentajes sin decimales de
      relleno y las cifras sin partir) y clásica (paneles del 303 y del 390, indicador «IVA soportado» de Gastos).
    - **Demo**: la del agricultor pasa a H01 y la del ganadero de porcino a H02.
  - *Tests:* unitarios `CompensacionesReagpTests` (9), `Modelo347CalculoTests` (+1), `ClaveRetencionTests` (+1) y
    las de retenciones con las subclaves nuevas; integración `ReagpFiscalEndpointsTests` (5); React
    `informes.test.tsx` (+4).
  - *Abierto:* quién figura como emisor del recibo en el SII (hoy la empresa) y si la base de retención excluye la
    compensación (hoy sí): a confirmar con la validación de la AEAT y la gestoría. No hay prorrata.
  - *Sigue:* T7e, informe de riesgo, maestro de entidades bancarias e informes de terceros.
- **T7e1 · Maestro de entidades bancarias.**
  - *Antes:* la entidad y el BIC de una cuenta salían de una lista fija de bancos españoles en el código; una caja
    que no estuviera, o un banco extranjero, quedaba sin entidad ni BIC, y no había dónde guardar su contacto.
  - *Ahora:*
    - `EntidadBancaria` del grupo: país, código de la entidad en el IBAN, nombre, BIC (del mismo país), teléfono,
      email, web, notas, alta/baja; sembrada con las 52 entidades estándar, que no cambian de código, se pueden
      ajustar y **restablecer**, y no se eliminan. Las propias se eliminan si no tienen cuentas.
    - Código de entidad leído del IBAN en 16 países (ES, PT, AD, FR, MC, IT, SM, DE, AT, CH, LI, BE, LU, NL, GB,
      IE), con la longitud de cada uno.
    - El maestro manda en la pestaña Bancos, `comprobar-iban`, mandatos SEPA, contactabilidad y las cuentas
      propias de Tesorería (puertos `IEntidadesBancarias` e `IConsultaCuentasPropias` en el Núcleo).
    - API `/entidades-bancarias` (lista, ficha, uso, alta, PUT parcial, restablecer, borrado protegido).
    - React: lista y ficha con pestañas Datos, Contacto y Cuentas en Maestros → Cobros y pagos; clásica:
      Ajustes → Condiciones comerciales → Entidades bancarias, con la ficha React embebida.
    - Migración `EntidadesBancarias`.
  - *Tests:* unitarios `EntidadBancariaTests` (27); integración
    `EntidadesBancariasEndpointsTests` (9); React `entidades-bancarias.test.tsx` (10).
  - *Fuera, a propósito:* el BIC de la cuenta de la empresa en la remesa y los pagos, si no lo tiene escrito, sigue
    saliendo de la lista estándar (las cuentas propias lo guardan al crearse).
  - *Sigue:* T7e2, informe de riesgo imprimible y ficha de situación de cliente y proveedor.
- **T7e2a · Ficha de situación de cliente y proveedor.**
  - *Antes:* para saber cómo estaba un cliente había que mirar la pestaña Riesgo, la lista de pedidos, la de
    albaranes y la de presupuestos por separado; del proveedor no había ninguna vista de lo abierto con él, ni nada
    imprimible.
  - *Ahora:*
    - Pestaña **Situación** en la ficha de cliente y de proveedor (React y clásica): avisos (baja, límite superado,
      bloqueos vigentes de su ámbito), cifras en recuadros y tablas de facturas o vencimientos pendientes, pedidos
      abiertos, albaranes pendientes de facturar, presupuestos abiertos (cliente) y últimas facturas.
    - Cliente: riesgo, disponible, vencido, por vencer, servido sin facturar, pedido sin servir, ventas del año con
      su variación y presupuestos vigentes. Proveedor: pendiente de pago frente a su límite, disponible, vencido,
      por vencer, recibido sin facturar, pendiente de recibir y de facturar y compras del año.
    - **Albaranes pendientes de facturar**: lo que falta por facturar de cada línea se atribuye a sus albaranes más
      recientes (`RepartoPendienteAlbaranes`, Núcleo); cuadra con el servido sin facturar del riesgo.
    - Pedidos de compra abiertos con lo recibido sin facturar, pendiente de recibir y de facturar
      (`PedidoCompra.Pendiente`, `ConsultarPendienteCompras`).
    - **Impreso PDF** de una página con la cabecera completa del tercero (domicilio, contacto, forma de pago,
      comercial, zona, tipo, límite) sobre una plantilla genérica de fichas imprimibles (`GenerarPdfFicha`,
      Documentos), reutilizable por otros módulos.
    - API `GET /clientes/{id}/situacion[/pdf]` y `GET /proveedores/{id}/situacion[/pdf]`. Sin migración.
  - *Tests:* unitarios `PendienteAlbaranesVentaTests` (6), `PendienteCompraPedidoTests` (5),
    `ImpresoSituacionTercerosTests` (8); integración `SituacionTercerosEndpointsTests` (5); React
    `situacion-tercero.test.tsx` (8) y las pestañas de `fichas-terceros.test.tsx`.
  - *Visto al probar, para su módulo:* sin serie asignada, los pedidos de venta y de compra y los albaranes salen
    como «1», «2» (la demo no les pone serie, a diferencia de facturas y presupuestos); va con las series de
    Ventas y Compras.
  - *Sigue:* T7e2b, informe de riesgo imprimible con filtros.
- **T7e2b · Informe de riesgo de clientes imprimible con filtros.**
  - *Antes:* solo había la lista `/clientes/riesgos` (todos los clientes, sin filtros, sin agrupar y sin impreso) y
    la columna Riesgo de la lista de clientes; no se podía sacar el riesgo de un comercial o una zona, ni
    imprimirlo, ni llevarlo a una hoja de cálculo.
  - *Ahora:*
    - `GET /informes/riesgo-clientes` con filtros por comercial, zona y tipo (con «sin asignar»), estados, con
      vencido, con límite, con bloqueo o aviso de ventas, riesgo mínimo, días de vencido mínimos y bajas; seis
      órdenes y agrupación por comercial, zona, tipo o estado con subtotales y totales.
    - Impreso PDF apaisado con la plantilla de la empresa y los filtros en el subtítulo (`/pdf`) y CSV completo de
      24 columnas con BOM (`/csv`, permiso `datos.exportar`).
    - `InformePdfColumna.Peso`: ancho relativo de columna en los informes PDF.
    - El resumen de `/clientes/riesgos` añade por vencer, abonos, cartera inicial, servido, pedido y días de vencido.
    - React: pantalla **Riesgo de clientes** (Ventas → Análisis, Tesorería → Análisis, Informes → Terceros) con
      filtros, cifras, tabla agrupada, «Imprimir» y «Exportar CSV»; el cliente abre su ficha en la pestaña
      Situación. Clásica: panel en Análisis de gestión → Cobros y pagos.
    - Sin migración.
  - *Tests:* unitarios `InformeRiesgoClientesTests` (13); integración `InformeRiesgoClientesEndpointsTests` (12);
    React `riesgo-clientes.test.tsx` (9).
  - *Sigue:* T7e3, listado de terceros imprimible con filtros y etiquetas/mailing.
- **T7e3a · Listado y detalle de terceros imprimible con filtros.**
  - *Antes:* no había forma de sacar un listado de clientes o proveedores con su domicilio, teléfonos, email y
    persona de contacto, ni filtrarlo por comercial, zona, provincia o código postal, ni imprimir la ficha completa
    de varios terceros (Hispatec: consulta general, detalle de datos, informes de situación).
  - *Ahora:*
    - `GET /informes/terceros` para clientes, proveedores, acreedores o proveedores y acreedores, con texto,
      comercial, zona, tipo, provincia (en cualquiera de sus lenguas), país, código postal y alta en rango, estado,
      potenciales, tipo de acreedor, bloqueos y email; agrupado por comercial, zona, tipo, provincia o país y
      ordenado por nombre, código, código postal o población. Respeta la visibilidad por actividades y pide además
      el permiso de ver esos terceros.
    - El email de cada uno es el que se usa para escribirle (general, ficha, otro uso o contacto principal) y la
      persona de contacto, la principal con su cargo.
    - Impreso del listado (`/pdf`), **detalle de datos** con la ficha completa de cada tercero (`/detalle/pdf`,
      seguidas o una por hoja) y CSV con BOM (`/csv`).
    - Documentos: libro de fichas (`LibroFichasPdf`, `GenerarPdfFicha.LibroAsync`) y peso de columna en las
      secciones de las fichas. Terceros: `IConsultaContactabilidad` lee el contacto de muchos sujetos a la vez.
    - El domicilio en una línea ya no repite la provincia cuando es la población en otra lengua, y agrupar por
      provincia junta «Valencia» y «Valencia/València» (`CodigosPostales.NombreOficial`).
    - React: pantalla **Listado de terceros** (Ventas → Análisis, Compras → Análisis, Informes → Terceros).
      Clásica: panel en Análisis de gestión → Terceros.
    - Datos de demostración con domicilio, teléfonos, emails y personas de contacto en clientes y proveedores.
    - Sin migración.
  - *Tests:* unitarios `ListadoTercerosTests` (17); integración `ListadoTercerosEndpointsTests` (20); React
    `listado-terceros.test.tsx` (13).
  - *Sigue:* T7e3b, etiquetas de correspondencia y mailing con el consentimiento de comunicaciones comerciales.
- **T7e3b · Etiquetas de correspondencia y mailing con el consentimiento de comunicaciones comerciales.**
  - *Antes:* no se podían sacar etiquetas para los sobres ni una lista de emails para un mailing, y no constaba si
    un tercero aceptaba publicidad por email (art. 21 LSSI) (Hispatec: etiquetas y cartas desde la consulta de
    terceros, marca de comunicaciones comerciales).
  - *Ahora:*
    - El sujeto guarda si acepta comunicaciones comerciales, desde cuándo y cómo consta; se edita en la pestaña
      Contacto de la ficha, se filtra y se marca en el listado y sale en su CSV y en el detalle de datos.
    - Etiquetas en hojas A4 de etiquetas adhesivas (6 formatos), con dirección fiscal o de envío, «A/A», nombre
      comercial, copias y posición de inicio; vista previa en JSON y PDF.
    - Mailing: solo los que aceptan, con email y sin repetir; los excluidos contados por motivo; opción de incluir
      a los clientes sin indicar (art. 21.2); CSV para combinar correspondencia.
    - Documentos: generador `GenerarPdfEtiquetas` con los formatos de etiquetas.
    - React: filtro «Publicidad por email» y diálogos **Etiquetas** (hoja para elegir dónde empezar y muestra) y
      **Mailing** (copiar emails para CCO, exportar CSV). Clásica: lo mismo en el panel del listado.
    - Datos de demostración con clientes que aceptan, que no y sin indicar.
    - Migración `ConsentimientoComunicaciones`.
  - *Tests:* unitarios `ComunicacionesComercialesTests` (6) y `CorrespondenciaTercerosTests` (13); integración
    `CorrespondenciaTercerosEndpointsTests` (15 casos); React `correspondencia-terceros.test.tsx` (6) y 2 en
    `ContactoSujeto.test.ts`.
  - *Sigue:* cerrar T7 en la matriz de carencias y pasar a Artículos.

## Hecho y pusheado (últimos incrementos)

- Facturación/Catálogo: **Tarifa en las líneas de venta** — al emitir, una línea con artículo y sin
  precio toma el de la **tarifa del cliente** (puerto `IResolverPrecioTarifa` en Núcleo, adaptador en
  Catálogo, usado en `ResolucionLineasFactura`; el precio explícito manda). UI: selector de artículo por
  línea en la factura que trae descripción, IVA y precio resuelto por tarifa. 4 tests de integración,
  docs. Cierra el módulo de tarifas. Regresión facturación 26/26 + 61/61.
- Informes: **Comisiones de comerciales** — informe que liquida comisiones por comercial en un periodo
  (factura→cliente→comercial, % sobre base facturada; ventas sin comercial aparte).
  `/informes/comisiones`, UI en *Análisis de gestión*, 1 test de integración end-to-end, docs. Completa
  el maestro de comerciales. UI: también se quitaron los «(opcional)», se modernizaron los select y se
  pasaron los párrafos de ayuda a tooltips (icono «i»).
- Facturación/Informes: **Cartera multiplazo** — `VencimientoFactura` (owned por Factura, generado al
  emitir con el calculador de la forma de pago). Aging y nueva **cartera por vencimientos**
  (`/informes/cartera-vencimientos`) expanden por plazo repartiendo el cobrado **FIFO**; el modelo de
  cobros (Movimiento contra la factura) no cambia. Calculador puro `CalendarioVencimientos` en Núcleo
  (compartido con FormaPago). Migración `VencimientosFactura`, UI en *Análisis de gestión*, tests
  (3 FIFO + 2 integración end-to-end) y `docs/modulos/cartera-multiplazo.md`. Regresión 31/31 verde.
  **Cierra el pendiente que dejaron los plazos de pago.**
- Organización: **Plazos de pago múltiples** en formas de pago (`FormaPago` gana NumeroPlazos,
  DiasEntrePlazos, DiaPagoFijo + calculador `CalcularVencimientos` que reparte el total en N
  vencimientos con día de pago fijo; `ResumenPlazos`). Migración `FormaPagoPlazos`, UI en el modal de
  forma de pago, 10 tests unitarios + 3 de integración, docs. **Pendiente (otro incremento):** hilar
  los N vencimientos en la cartera (hoy la factura guarda un único FechaVencimiento).
- Terceros: maestro **Transportistas** (`Transportista`: nombre único, código, NIF, teléfono, email) +
  asignación `Cliente.TransportistaHabitualId`. API `/transportistas`, migración `Transportistas`,
  UI *Datos maestros → Transportistas* + desplegable en ficha de cliente, 4 tests unitarios + 4 de
  integración, docs. Parte general (no agro).
- Terceros: maestro **Zonas / rutas de reparto** (`ZonaReparto`: nombre único, código, día de
  reparto 1–7, orden, activa) + asignación `Cliente.ZonaRepartoId`. API `/zonas-reparto`, migración
  `ZonasReparto`, UI *Datos maestros → Zonas/rutas* + desplegable en ficha de cliente, 6 tests
  unitarios + 5 de integración, docs. Parte general (no agro).
- Catálogo: **Tarifas / listas de precios** (entidades `Tarifa` + `PrecioTarifa`: nombre/código
  únicos, vigencia, por-defecto exclusiva, descuento y precio neto). Resolución de precio en
  cascada **tarifa del cliente → tarifa por defecto → catálogo**. Asignación `Cliente.TarifaId`.
  API `/tarifas` (CRUD + líneas + `resolver-precio`), migraciones `Tarifas` y `ClienteTarifa`,
  UI *Condiciones comerciales → Tarifas* con gestión de líneas + desplegable en ficha de cliente,
  15 tests unitarios + 7 de integración, `docs/modulos/tarifas.md`. **Hueco general (no agro).**
  Pendiente: enganchar la resolución en las líneas de pedido/factura de venta (incremento futuro).
- Terceros: maestro de **agricultores/socios** (agregado `Agricultor` en paralelo a Cliente/
  Proveedor: código único por grupo con raíz 400, IBAN e IRPF agrario, condición de socio con
  nº y fecha de alta, `SujetoId`). API `/agricultores` (CRUD + búsqueda + siguiente-código),
  migración `Agricultores`, UI *Datos maestros → Agricultores / Socios*, 13 tests unitarios +
  6 de integración, docs. **Es la base de la cadena agro: recepción → anticipos → liquidación.**
- `d9317f2` — Terceros: maestro de **comerciales/agentes** y asignación en cliente
  (dominio `Comercial`, API `/comerciales`, migración, 9 tests unitarios + 6 de
  integración, docs en `docs/modulos/terceros.md`). **Incremento cerrado.**
- `173ed97` — UI: estilo limpio también en facturas, sujetos, artículos y gastos.
- `34930d1` — UI: columnas elegibles y multifiltro en los listados paginados.

### Parte general (completar ERP con lo que funciona de Hispatec, sin agro)

- `b3ae752` — Terceros: maestro de **agricultores/socios** (base de la cadena agro).
- `9387b40` — Catalogo: **tarifas / listas de precios** con descuento y resolución
  de precio en cascada (tarifa cliente → tarifa base → precio artículo).
- `c88d64f` — Terceros: **zonas / rutas de reparto** y asignación a cliente.
- `dc71ef7` — Terceros: **transportistas** y transportista habitual del cliente.
- `ab350a6` — Organización: **plazos de pago múltiples** en formas de pago
  (nº plazos, días entre plazos, día fijo + `CalcularVencimientos`).
- `2649bfc` — Facturación/Informes: **cartera de cobro multiplazo** (vencimientos por
  factura, aging, reparto FIFO del pendiente por vencimiento).
- `1b8ed66` — UI: quitar «(opcional)» y modernizar los desplegables.
- `2250f5b` — UI: tooltips al pasar el ratón en vez de párrafos de ayuda.
- `d4420fe` — Informes: **liquidación de comisiones de comerciales** (% sobre base).
- `fe3f6c8` — Facturación: aplicar la **tarifa del cliente en las líneas de venta**
  (puerto `IResolverPrecioTarifa` en Núcleo + adaptador en Catálogo).
- `5251842` — Factura: **referencia externa + observaciones** (respuesta a «la pantalla
  de factura muy floja»): `Factura.Referencia` (60) y `Factura.Observaciones` (1000),
  `EmitirFacturaComando`, columnas EF + migración, `FacturaDto`, PDF (líneas *Ref.* /
  *Vencimiento* en cabecera + bloque de observaciones), UI del modal con tooltips, 2 tests.

### Enriquecimiento de la factura (los 4 pedidos por el usuario)

- **Factura: comercial/vendedor** — `Factura.ComercialId` + `ComercialNombre` congelados al
  emitir (comando → cliente → ninguno), migración `FacturaComercial`, `FacturaDto` +
  `FacturaResumen`, PDF (línea *Comercial*), modal (desplegable *Comercial*) y ficha de
  detalle; la **liquidación de comisiones** pasa a usar el comercial congelado de la factura
  (cae al del cliente en facturas antiguas). 3 tests de integración. **Pendiente de commit.**
- **Factura: almacén de salida + dirección de envío** — `Factura.AlmacenId`/`AlmacenNombre`
  (congelado vía puerto `IConsultaAlmacenes`, Inventario→Núcleo→Facturación) y `DireccionEnvio`
  (texto, 300). Comando, `FacturaDto`, migración `FacturaAlmacenEnvio`, PDF (*Almacén* en
  cabecera + bloque *Enviar a*), modal (desplegable almacén + cuadro de envío) y ficha. 3 tests.
  **Pendiente de commit.** *(autocompletar el envío desde las direcciones del sujeto: futuro)*
- **Factura: entrega/Incoterms + portes** — `Factura.Incoterm` (Incoterms 2020 validados),
  `TransportistaId`/`TransportistaNombre` (congelado; defecto = transportista habitual del cliente)
  y `Portes` (`NoAplica`/`Pagados`/`Debidos`, conversor con parseo seguro). Enum `PortesFactura`,
  comando, `FacturaDto`, migración `FacturaExpedicion`, PDF, modal (3 selectores) y ficha. 3 tests.
  **Pendiente de commit.** El importe de los portes sigue yendo como cargo de documento.
- **Factura: descuento por pronto pago** — `Factura.DescuentoProntoPago` (0–100, acotado). Se aplica
  en la emisión como **abono** «Descuento por pronto pago (X%)» con el IVA de la 1ª línea, así reduce
  base/IVA/total (y los vencimientos de la cartera) por el motor de cargos. Comando, `FacturaDto`,
  migración `FacturaProntoPago`, PDF (*Pronto pago: X%*), modal y ficha. 2 tests. **Pendiente de commit.**
- Tarifa también en pedido/albarán. *(futuro)*

**Los 4 incrementos de enriquecimiento de la factura pedidos por el usuario quedan cerrados.**

### UI de listas + Parámetros

- `f47ae05` — UI: pantalla de **facturas** con KPIs, avatar de cliente y acciones icono.
- `b961a51` — UI: mismo estilo en **clientes, presupuestos y gastos** (gancho `resumen` reutilizable
  en el componente de listados + helpers `_cliCell`/iconos de acción).
- **Parámetros · codificación de maestros** — sección *Parámetros* en Administración (base tipada, no
  la bolsa clave/valor de Hispatec). Agregado `ParametroCodificacion` (Organización, por grupo),
  puerto `IFormatoCodigos` (Núcleo) consumido por Terceros, longitud fija de código con relleno de
  ceros para **cliente/proveedor/agricultor** (0–12). `EstablecerCodigoExacto` conserva el relleno
  del autonumerado sin romper la normalización manual. API `/parametros/codificacion`, UI con vista
  previa, migración `ParametroCodificacion`, 5 tests de integración (+85 unit terceros y 82 integración
  de terceros en verde). Estudio de los parámetros de Hispatec en `docs/modulos/parametros.md`.
  **Pendiente de commit.**

### Artículos y familias (módulo 2 de la auditoría)

- **A1 Ficha del artículo completa** — código obligatorio y único por grupo con autonumeración, clase, descripción corta y
  comercial, alias, observaciones, usos (se vende / se compra), imagen, baja / reactivar / eliminar; los documentos solo
  ofrecen y aceptan lo que se vende o se compra; composición editable sin ciclos; ficha React con pestañas en las dos
  interfaces (retirado el modal clásico) y «Duplicar». Migración `ArticuloIdentificacion`. Ver `docs/modulos/catalogo.md`.
- **A2 Unidades de medida y códigos de barras** — maestro de unidades del grupo (43 estándar con código EDI y sinónimos,
  propias, unificar), hasta 20 unidades por artículo encadenadas (palé de 40 cajas de 5) con su tara, varios códigos de barras
  por artículo y por unidad con dígito de control, lectura por código (EAN, DUN-14, etiquetas GS1) en documentos, almacén,
  compras y punto de venta, y compras en la unidad de compra con el factor congelado en la línea. De paso: los tickets del
  punto de venta clásico descuentan existencias, la reposición ya no mezcla unidades base y de compra, y pedir desde ella deja
  el proveedor elegido. Migraciones `UnidadesYCodigosBarras` y `UnidadEnPedidoCompra`. Ver `docs/modulos/catalogo.md`.
- **A3a Fiscal del artículo** — IVA de venta y de compra del catálogo de la empresa (antes, cuatro tipos fijos en el código),
  «sin recargo» por artículo, herencia de la familia más cercana, tipos e informes del IGIC, y los desplegables de IVA de las
  dos interfaces con los tipos de la empresa. Al facturar un pedido de compra, cada artículo va a su IVA y sale un gasto por
  tipo, con propuesta previa. De paso: los documentos guardan códigos de IVA de hasta 15 caracteres, como el catálogo (con más
  de 10 fallaban al grabar). Migraciones `FiscalidadArticulo` y `CodigoIvaQuince`. Tests: `CatalogoIvaTests`,
  `FiscalidadArticuloEndpointsTests`. Ver `docs/modulos/catalogo.md` y `docs/tipos-de-iva.md`. Observado para el módulo de
  Impuestos: el devengado del 303 no incluye la cuota del recargo de equivalencia.
- **A3b Cuentas contables por artículo y familia** — cuentas de ventas, compras y sus devoluciones en cada empresa, con
  excepciones por tipo de cliente o proveedor y herencia artículo → plantilla → familia → familia madre. El asiento reparte la
  base por líneas (antes, toda a la cuenta del primer artículo) y se ve antes de contabilizar, con el porqué de cada cuenta:
  pestaña «Pendientes» de Contabilidad en React y «Ver asiento» en la clásica. De paso: las cuentas que ya se podían escribir
  en la familia no las usaba la contabilización; las reglas valen también para subfamilias; los albaranes llevan el tipo del
  tercero; la `4309` queda a cero aunque la factura lleve descuento; el IGIC va a `4727`/`4777`. **Cambia de orden**: la cuenta
  del artículo o la familia va por delante de la del proveedor. Migraciones `CuentasArticulo`, `RepartoPorLineas`,
  `RepartoContable` y `TiposEnCuentasDeArticulo`. Ver `docs/modulos/contabilidad.md` y `docs/modulos/catalogo.md`.
- **A3c1 Regularización de existencias** — el almacén se valora a una fecha y el asiento lleva los libros a ese valor, cuenta a
  cuenta (`30x` contra `61x`/`71x`), con las cuentas de existencias y variación del artículo, su familia o su clase. Se ve antes
  de contabilizar, se puede ajustar lo que queda en cada cuenta y la última se anula con su contrasiento. Pestaña «Existencias»
  de Contabilidad en React; en la clásica, junto al cierre, que ahora avisa si faltan por regularizar a 31/12. **Cambia
  importes**: el PMP es ahora móvil (promediaba todas las compras de la historia) y el FIFO va por capas (valoraba todo a la
  entrada más antigua); afecta también al coste del material de los proyectos. La PyG normalizada no tenía epígrafe para las
  `71`. Migración `RegularizacionExistencias`. Ver `docs/modulos/contabilidad.md` y `docs/modulos/inventario.md`.
- **Reposición** — se propone un artículo con el mayor entre su stock mínimo y su punto de pedido (el punto de pedido tapaba el
  mínimo) y se descuenta lo que ya está pedido y no ha llegado (se proponía otra vez). `Catalogo/Dominio/PropuestaReposicion.cs`.
- **A3c2a Consumo interno** — lo que la empresa gasta de su almacén se registra y se ve en «Stock» (no tenía pantalla), se valora
  con el método de la empresa (sin coste indicado se quedaba a 0 €), va a la cuenta de consumo del artículo o su familia contra la
  variación de existencias y se puede anular (vuelve al almacén, sale del proyecto y se revierte el asiento). De paso: las
  entradas de stock piden coste, caducidad y ubicación, que la API ya admitía; el centro de coste del consumo ha de existir y
  estar activo; un centro dado de alta como inactivo se guardaba activo. Migración `ConsumoInterno`. Ver
  `docs/modulos/inventario.md`.
- **A3c2b Centro de coste por defecto** — de cada artículo y familia en cada empresa, heredado como sus cuentas. Reparte entre
  centros las facturas, tickets y gastos que no indican uno, y lo propone el consumo interno. En los informes por centro, lo
  consumido pasa del centro del artículo al que consume, sin cambiar el total. React no enseñaba ni pedía el centro en facturas y
  gastos. De paso: un centro que no existe ya no se admite (se guardaba y no salía en ningún informe), y no se pierde al facturar
  un pedido de compra ni al rectificar; en «Análisis por centro» de React, gastar de menos salía en rojo. Migraciones
  `CentroCosteArticulo`, `RepartoCentros` (Facturación y Gastos) y `CentroOrigenEnConsumo`. Ver `docs/modulos/centros-coste.md`.
- Observado para Ventas y Compras: los pedidos y albaranes admiten centro de coste en la API, pero ninguna pantalla lo pide.
- **A4a Familias completas** — código único con numeración, prefijo para el código de sus artículos, y clase, unidad, IVA,
  proveedor, margen objetivo, usos, control de stock, trazabilidad, Intrastat y país para los nuevos, heredados de la familia de
  la que cuelga. Ficha React con pestañas en las dos interfaces (retirado el modal clásico), baja con sus subfamilias, y dos
  procesos sobre los artículos que ya tiene: ponerles los valores de la familia (viendo antes qué cambia) y pasarlos a otra. De
  paso: las variantes no llevaban la familia ni la logística de su plantilla; filtrar por una familia no enseñaba los artículos
  de sus subfamilias; un artículo de una familia de baja no se podía guardar; cambiar el nombre de una familia dejaba el antiguo
  en los artículos y en las reglas de contabilización; se podía eliminar una familia con comisiones o reglas; un margen fuera
  de rango se perdía sin avisar; la importación CSV no tenía familia. Migraciones `FamiliaCompleta` y `FuncionesFamilia`. Ver
  `docs/modulos/catalogo.md`.
- **A4b Características** — tipos de dato (lista, número con unidad y límites, texto, sí o no, fecha), las que lleva cada familia
  con herencia, orden y obligatoriedad, valor de cada artículo desde una fecha con su histórico, variantes elegidas del catálogo y
  creadas por combinación, y columnas y filtros en la lista de artículos. De paso: podía haber dos características con el mismo
  nombre y dos variantes iguales; los atributos de las variantes eran texto libre, sin relación con el catálogo; se podía eliminar una
  característica en uso; la tabla no tenía aislamiento por grupo en la base de datos. Migración `CaracteristicasCompletas`. Ver
  `docs/modulos/catalogo.md`.
- **Separación entre empresas en la base de datos** ✅: las 35 tablas con `empresa_id` o `grupo_id` que solo filtraba la aplicación
  (sujetos, tarifas, vencimientos, lotes, ajustes, empresas, accesos…) llevan su regla (migración `AislamientoCompleto` en ocho
  módulos), y la separación actúa **también en la instalación en un equipo**: hasta ahora la aplicación trabajaba como `postgres`, y
  PostgreSQL no aplica estas reglas a un superusuario, así que ninguna de las 111 tablas estaba protegida ahí. Al arrancar, la
  aplicación crea el rol `alxor_app` y trabaja con él; el instalador no cambia. Arreglado de paso: con un rol restringido (cloud) la
  facturación periódica y los webhooks no encontraban ninguna empresa y no hacían nada, sin avisar; el buzón de facturas no fijaba el
  grupo; y cualquier usuario podía crear una empresa dentro de un grupo ajeno si conocía su identificador. Pruebas:
  `AislamientoBaseDatosTests` (recorre todas las tablas) y `SeparacionEntreGruposTests`. Ver `docs/seguridad.md`.
- **A5a Condiciones y precios de compra por proveedor** ✅ — de cada proveedor del artículo, su referencia y descripción, unidad de
  pedido, mínimo, múltiplo, plazo, unidad y divisa del precio, y precios con vigencia, tramos por cantidad, dos descuentos, PVP
  recomendado y origen, con su histórico. Pestaña Proveedores con el precio de hoy por unidad y un diálogo de condiciones. La
  reposición propone con el mínimo, el múltiplo y el precio de la cantidad que se va a pedir, en euros. Un solo proveedor
  habitual, el de la ficha (desaparece «preferente», que podía contradecirlo). De paso: un proveedor sin plazo ganaba como el más
  rápido; un artículo con un proveedor de baja no se podía guardar; un diálogo se cerraba al seleccionar texto y soltar fuera.
  Migración `CondicionesDeProveedor`. Ver `docs/modulos/catalogo.md`.
- **A5b Compras con las condiciones del proveedor** ✅ — la línea del pedido toma del proveedor la unidad, el precio de su tramo, dos
  descuentos y su referencia, con precio de 6 decimales, y avisa de mínimos y múltiplos. Al recibir a otro precio, el nuevo queda como
  el del proveedor desde el día del pedido (se puede no guardar; dos ajustes de empresa) y se anota la última compra. Aprovisionamiento
  compara proveedores, propone al habitual, al más barato o al más rápido, y deja cambiar proveedor y cantidad antes de crear los
  pedidos. No se propone pedir a proveedores de baja o bloqueados. De paso: un diálogo que no se podía guardar por un error se quedaba
  con el botón desactivado; «0.125» se leía como 125. Migraciones `DescuentosEnPedidoCompra` y `UltimaCompraAProveedor`. Ver
  `docs/modulos/compras.md`.
- **A5c Precios de compra de todos los artículos** ✅ — pantalla Compras → Precios de compra: qué cuesta cada artículo en cada
  proveedor un día, lo que ha cambiado, quién lo da más barato, hasta cuándo vale y la última compra, con PDF y CSV. Cambio en bloque
  (porcentaje, importe o descuentos, con redondeo) e importación de la tarifa del proveedor en Excel o CSV, reconociendo sus
  columnas; las dos enseñan antes cómo queda cada precio. Una tarifa nueva espera a que acabe la oferta en curso.
  **Con esto A5 queda cerrado.**
- **A6a Tarifas de venta completas** ✅ — precios de un artículo, de una familia o de todos, por fechas y por cantidad, en la unidad que se
  venda, fijos o a partir de la ficha (menos %, más %, más o menos un importe); tarifa en otra divisa, con IVA incluido y de todo el
  grupo o de una empresa; copia, baja, clientes e histórico con quién cambió cada precio. Lista y ficha React con pestañas, el
  precio en cada tarifa desde la ficha del artículo, y la interfaz clásica abre estas mismas fichas. La factura toma el
  precio de la fecha y la cantidad de la línea. De paso: el portal no miraba la tarifa por defecto ni las fechas de la tarifa; se
  podía eliminar una tarifa con clientes; la lista de divisas pedía permiso de contabilidad. Migración `TarifasCompletas`.
  Ver `docs/modulos/tarifas.md`.
- **A6b1 Precios especiales y tarifa de cada cliente** ✅ — precios acordados con un cliente o con un tipo de cliente, en todas las empresas
  o en una, con sus fechas, tramos, divisa y notas, fijos o a partir de su tarifa (el descuento se suma o la sustituye). Van antes que la
  tarifa y dicen por qué sale cada precio. Pestaña Precios en las fichas de cliente y de tipo, con copia de otro cliente, consulta de un
  precio e histórico; quién tiene precio especial, en la ficha del artículo. Tarifa propia del cliente en cada empresa, y ponerla o
  quitarla a varios a la vez. La factura y el portal ya los aplican. Migraciones `PreciosEspeciales`, `TarifaPorEmpresa` y
  `UsoPreciosEspeciales`.
- **A6b2 Un solo precio en todos los documentos** ✅ — presupuesto, pedido, factura, ticket, periódica y portal llevan el precio y el descuento del
  cliente, por fecha y cantidad, con 6 decimales, y dicen de dónde salen. Si su tarifa no deja cambiarlo, tampoco los documentos; lo ya
  acordado se respeta. Las tres pantallas React de venta comparten el editor de líneas; los presupuestos y las periódicas, que solo se
  podían crear, se abren y se cambian. Periódicas con precio fijo o según tarifa en cada emisión. Punto de venta con cliente. De paso: el
  presupuesto perdía el artículo de sus líneas al corregirlo en la interfaz clásica, y el detalle del pedido no decía el descuento.
  Migración `PrecioLineaSeisDecimales`. Ver `docs/modulos/tarifas.md`.
- **A6c1 Calcular e importar precios de venta** ✅ — poner precio a muchos artículos a la vez en una tarifa, o en los precios especiales de un cliente
  o de un tipo: desde el que tienen, la ficha, otra tarifa, el coste de la ficha, el medio o el de la última entrada, con un porcentaje, un
  importe, un descuento, un margen o el objetivo de cada familia, y con redondeo comercial (,95 y ,99). Lectura de los precios de un Excel o
  CSV. Las dos enseñan antes cómo quedan, y el histórico dice cómo se calculó cada uno. Las variantes que parten de lo mismo llevan un solo
  precio. De paso: los botones de un diálogo largo están siempre a la vista. Migración `DetalleCambioPrecio`. Ver `docs/modulos/tarifas.md`.
- **A6c2a Lista de precios de venta** ✅ — pantalla Ventas → Precios de venta, también desde la ficha de la tarifa, del cliente y del tipo: lo que cuesta
  cada artículo un día, con sus cantidades, su descuento, sus ofertas y de dónde sale, con IVA o sin él, y comparado con otro día. PDF para el
  cliente (con sus descuentos o solo con el precio final), envío por correo y CSV que se vuelve a leer. Los informes de precios de compra y
  de venta comparten formato. Ver `docs/modulos/tarifas.md`.
- **A6c2b Cambios de precio** ✅ — pantalla Ventas → Cambios de precio, también desde el histórico de la tarifa, del cliente y del tipo, y desde la
  ficha del artículo: lo que ha cambiado entre dos días en todas las tarifas, los precios especiales y las fichas, con el precio al que sustituye,
  cuánto cambia, quién y cómo. Impreso y CSV. El histórico de la ficha ya dice quién cambió el precio. De paso: en los informes impresos las filas
  de varias líneas no se parten entre dos páginas. Migración `SustituyeYUsuarioEnPrecios`. Ver `docs/modulos/tarifas.md`. **Con esto queda cerrado
  A6.**
- **Día y hora de la empresa** ✅ — «hoy» es el día en el domicilio de la empresa (la península, o Canarias con código postal 35 o 38), no el de UTC, que
  de madrugada aún es ayer: fechas y series de los documentos, vencimientos, informes, avisos, impresos, ficheros y procesos nocturnos. Las tres
  interfaces y el portal usan el mismo día, esté donde esté el ordenador. De paso: el registro VERI\*FACTU declaraba la hora en UTC y ahora lleva la
  de la empresa con su huso; los anteriores siguen valiendo tal como se generaron. La copia diaria se hace a su hora en España aunque el servidor
  esté en otra. Dos pruebas impiden volver a sacar el día de otro reloj. Migración `HusoDeLosRegistrosVerifactu`. Ver
  `docs/modulos/organizacion.md`.
- **A7a Lotes y caducidad** ✅ — vida útil, días mínimos al servir y qué lote sale primero (el que antes caduca o el que antes entró), en la ficha del
  artículo y en la de la familia. Nada entra en el almacén sin su lote o su número de serie si el artículo los lleva: recepciones en varios lotes,
  entradas a mano, fabricación, stock inicial e importaciones, con la caducidad de la vida útil si no se indica. Lo caducado y lo que no llega a los
  días mínimos no se sirve ni se reserva. Caducidades dice qué ya no se puede servir y de dónde vino, y corrige un lote. El pedido enseña sus
  recepciones. De paso: una línea recibida en dos lotes entraba toda en el primero; la fabricación no encontraba los componentes que estaban en un
  lote o en una ubicación; las reservas contaban con lo caducado; y el stock inicial o la factura de proveedor importada que no podían entrar en el
  almacén no lo decían. Migraciones `ReglasLote`, `FichaLoteCompleta`, `LotesAlbaranCompra` y `LotesOrdenFabricacion`. Ver
  `docs/modulos/lotes-caducidad.md`.
- **A7b1 Existencias del artículo y dónde se guarda** ✅ — la ficha tiene la pestaña «Existencias»: lo que hay por almacén, ubicación y lote, lo
  reservado y para qué pedido, lo que ya no se puede servir y los movimientos con su almacén, lote y documento, traspasos incluidos. Desde ahí se dan
  entradas, salidas, ajustes y traspasos con lo que hay de verdad en cada sitio. El artículo o su familia dicen en qué ubicación de cada almacén se
  guardan, para lo que sirva cualquiera o un proveedor concreto, y ahí va todo lo que entra sin decir dónde. Un traspaso conserva los lotes, lleva
  motivo y referencia, y también mueve dentro del mismo almacén. De paso: la ubicación por defecto solo la usaban las recepciones y se podía repetir;
  y una regla suya impedía eliminar un artículo sin usar. Migraciones `UbicacionDefectoFamilia` y `SoltarArticulo`. Ver `docs/modulos/inventario.md`.
- **A7b2a Niveles de stock por almacén y temporada** ✅ — además de los niveles de la ficha, cada almacén puede tener los suyos, todo el año o en
  una temporada, con su punto de pedido, sus múltiplos y cómo se repone: comprando a un proveedor o trayéndolo de otro almacén. Migraciones
  `NivelesStock` (Inventario) y `SoltarNivelesArticulo`. Ver `docs/modulos/inventario.md`.
- **A7b2b Una sola reposición e informe de niveles** ✅ — había dos listas que no se conocían (lo que faltaba para los pedidos y lo que bajaba de sus
  niveles) y podían pedir lo mismo dos veces. Ahora hay un solo cálculo, por almacén y en toda la empresa, que cuenta los pedidos, la fabricación, lo
  que está en camino, los borradores y lo que un almacén va a llevarse de otro. La pantalla «Reposición» crea los pedidos, uno por proveedor y almacén de
  entrega, los traspasos y las órdenes de fabricación. El informe «Niveles de stock» dice qué está bajo mínimo, por reponer o sobre máximo, y se exporta e
  imprime. De paso: un servicio propio ya no sale como compra pendiente. Se retiran `/productos/reposicion` y `/compras/necesidades-venta`. Ver
  `docs/modulos/compras.md`.
- **A7c1 Marcas y fabricantes** ✅ — eran texto libre y ahora son dos maestros con su ficha: la marca con su fabricante, y el fabricante con su
  domicilio, su contacto y, si es de fuera de la UE, su responsable en ella, y con aviso de lo que falta para vender a distancia. En el artículo se
  siguen escribiendo: se reconocen sin distinguir mayúsculas ni acentos, y la que no existe se crea. Cambiar el nombre lo cambia en los
  artículos y dos repetidas se unifican. Filtran artículos, precios de venta y cálculo de tarifas. La importación de artículos lee además marca,
  fabricante, pesos, medidas, país y código Intrastat, y los países se eligen de la lista ISO completa. Migración `MarcasYFabricantes`. Ver `docs/modulos/catalogo.md`.
- **A7c2 Códigos de mercancía** ✅ — el código Intrastat era un texto libre. Ahora hay un maestro con su descripción, su unidad suplementaria y
  hasta cuándo vale, que se busca desde el artículo y la familia. El artículo dice cuántas unidades suplementarias lleva la suya, calculadas cuando
  salen de su unidad o de su peso. La nomenclatura de cada año se importa entera, con vista previa y aviso de los códigos en uso que
  desaparecen, que se sustituyen de una vez en todos sus artículos. «Artículos incompletos» dice a cuáles les falta algo para declararlos. La
  importación de artículos lee también las unidades suplementarias. Migración `CodigosMercancia`. Ver `docs/modulos/catalogo.md`.
- **A7c3a Volumen, bulto y mercancía peligrosa** ✅ — el artículo dice cuánto ocupa, en cuál de sus unidades se transporta y si es mercancía peligrosa:
  su entrada del ADR, cómo viaja (completo, cantidad limitada o exento), el nombre técnico y los litros o kilos por unidad, que se calculan si
  se puede. Maestro de mercancías peligrosas con la importación de la Tabla A del ADR (vista previa, bajas y aviso de las que están en uso) y
  «Artículos peligrosos» con lo que le falta a cada uno. La tabla de unidades cabe en un portátil y en el móvil lleva sus títulos. La importación
  no se ha probado con el Excel del Ministerio, solo con uno que imita sus columnas. Migración `MercanciasPeligrosas`. Ver `docs/modulos/catalogo.md`.
- **A7c3b Carta de porte desde el albarán** ✅ — la carta sale del albarán ya rellena: cliente, destino, portes, transportista con su vehículo y su
  conductor, y la mercancía con los lotes que salieron. Los bultos, el peso, el volumen y lo que pide el ADR se calculan de las fichas de los
  artículos y se recalculan al cambiar la cantidad. Suma los puntos de la exención 1.1.3.6 y avisa del certificado ADR del conductor y del
  equipo del vehículo, que ahora están en la ficha del transportista. El PDF es también el documento de transporte del ADR. Las líneas del
  albarán de venta conservan su orden. Migraciones `TransportistaAdr` y `CartaPorteDesdeAlbaran`. Ver `docs/carta-de-porte.md`.
- **A7c4 DeCA, documento electrónico de control del transporte** ✅ — obligatorio desde el 5 de octubre de 2026 (Orden FOM/2861/2012 y Resolución de 5
  de junio de 2026). La carta sabe si lo necesita, dice lo que le falta y lo emite: un PDF con su código QR que un agente descarga sin
  identificarse durante un año. Si algo cambia, pide el motivo y el PDF conserva lo que decía, tachado, con la misma dirección; anular la carta
  también lo anula. Se envía por correo o por WhatsApp. **Pide que el ERP se vea desde internet por https** en la dirección puesta en Parámetros ›
  Ajustes › Transporte (basta publicar `/deca/`). Queda para Ventas un DeCA para varios envíos; no usa plataformas eFTI. Migración `Deca`. Ver
  `docs/carta-de-porte.md`.
- **Orden de las líneas de los documentos** ✅ — facturas, pedidos (y sus cargos), presupuestos, periódicas, solicitudes,
  pedidos y albaranes de compra, asientos, recuentos, clasificaciones y órdenes de fabricación guardan el puesto de cada línea
  (`orden`) y salen siempre como se escribieron; antes salían en el orden de su identificador, que es aleatorio. Lo que ya
  existía recibe uno fijo en la migración (`OrdenLineasSql.Numerar`): el albarán sigue el de su pedido y el asiento pone
  primero el debe. La hoja de recuento va por ubicación. Pruebas: `OrdenDeLineasTests`.
- **A7d Kits y escandallos** ✅ — un artículo compuesto dice ahora si es un kit (se vende como uno y salen del almacén sus componentes, sin
  existencias propias) o si se fabrica (con su merma). Su precio y su coste pueden salir de los de sus componentes, con ajustes, y se
  recalculan solos al cambiar uno. La línea de venta guarda lo que llevaba el kit, así que servir, anular o rectificar mueve lo que se vendió
  aunque el kit cambie después; los impresos lo detallan si se quiere. Antes, vender un compuesto no movía sus componentes. Migraciones
  `KitsYEscandallos`, `KitDeLinea` y `CantidadUnitariaPlan`. Ver `docs/modulos/catalogo.md`.
- **A7e Referencias del cliente** ✅ — cada cliente, o cada tipo de cliente, puede tener su código, su nombre y su código de barras para un
  artículo, con fechas. Sale como «Ref. cliente» en presupuesto, pedido, albarán, factura, ticket y Facturae, y la línea lleva el nombre que le da
  el cliente si no se escribe otro. Con el cliente elegido, buscar y leer códigos entienden los suyos. Se copian de otro y se importan de
  Excel. También en la lista de precios del cliente y en el portal, que ya no ofrece los artículos que no se venden. Migraciones
  `ReferenciasCliente`, `ReferenciaClienteDeLinea` y `UsoReferenciasCliente`. Ver `docs/modulos/catalogo.md`.
- **A7f1 Impuesto de los envases de plástico: fichas y ventas** ✅ — la ficha del artículo dice qué plástico lleva, cuánto es reciclado con su
  certificado, cómo tributa y si el envase lo fabrica la empresa. Al facturar lo que fabrica se añade el impuesto en su línea (0,45 €/kg, con
  el IVA de la mercancía), o va dentro del precio según el ajuste; presupuesto y pedido lo avisan. Lo exento y lo que sale de España lo dice la
  factura con su artículo de la ley. Se contabiliza en la 4755. Migraciones `PlasticoArticulo`, `ImpuestoPlasticoCliente` y
  `PlasticoEnVentas`. Ver `docs/modulos/catalogo.md` y `docs/modulos/facturacion.md`.
- **A7f2 Modelo 592 y A22** ✅ — pantalla Impuestos → Envases de plástico: el 592 de quien fabrica y de quien compra en la UE, y la devolución
  del A22, por trimestre o mes, con sus casillas, su libro (PDF y CSV), el cuadre con el almacén, lo que hay que decidir de las
  rectificativas, el asiento y las declaraciones presentadas con su pago y su anulación. La recepción de compra guarda el plástico de lo que
  entra. De paso, la salida del almacén de una venta lleva la **fecha del documento** (antes, la del día en que se hacía), así que las
  existencias a una fecha ya no cuentan lo vendido. Migraciones `PlasticoRecibido` e `ImpuestoPlastico`. Falta contrastar el CSV del libro con
  el diseño de la sede. Ver `docs/modulos/modelo-592.md`.
- **A8a Costes, márgenes y comisión por artículo** ✅ — la ficha enseña lo que cuesta el artículo de cada forma (ficha o componentes, medio, FIFO,
  última entrada y cada proveedor), lo que deja y a cuánto venderlo para llegar al margen de su familia; el margen se puede escribir. Informe
  **Márgenes** con los que no llegan, con los precios de la ficha o de una tarifa, en PDF y CSV, y cambio en bloque de los precios de venta o de
  compra de las fichas viendo antes cómo quedan. Artículo y familia pueden fijar la **comisión** del comercial, que sustituye a su general (no a
  lo pactado por cliente o familia). El histórico dice cómo se cambió cada precio. Migración `ComisionArticuloYProcesoPrecio`. Los tickets
  siguen con la comisión general. Ver `docs/modulos/catalogo.md` e `informes.md`.
- **A8b Muchas fichas a la vez** ✅ — página **Importar artículos**: da de alta y cambia artículos desde un Excel o un CSV con todos los datos de
  la ficha, viendo antes qué pasa con cada fila y sin que una con error estropee a las demás. En la lista se eligen artículos (o toda la
  búsqueda) para cambiarles datos o precios, copiarlos, darlos de baja, eliminarlos o exportar sus fichas a un Excel que se puede volver a
  importar. Sin migración. Fuera: datos adicionales y crear variantes desde el fichero. Ver `docs/modulos/catalogo.md`.
- **A8c Etiquetas, códigos de barras, catálogo y varias actividades** ✅ — etiquetas de artículos con código de barras y precio, en hojas o en
  rollo, desde la lista, la ficha, un lote o la recepción de una compra, viendo antes cómo salen; con lote y caducidad en las barras si caben.
  Informe **Códigos de barras** (los que hay, los que faltan y los que no cumplen su dígito de control). **Catálogo con fotos** de cualquier
  tarifa o cliente, con precios o sin ellos, impreso o por correo. Un artículo puede ser de **varias actividades**. Migración
  `OtrasActividadesArticulo`. Los códigos se han comprobado con un lector de programa; falta probarlos en papel con el lector y las etiquetas
  del cliente. Ver `docs/modulos/catalogo.md`, `informes.md` y `documentos.md`. Con esto queda cerrado el módulo de **Artículos**.
- **AL1 Almacenes y ubicaciones completos** ✅ — ficha del almacén a página completa: tipo (local, depósito en casa de un tercero, vehículo,
  tránsito), dirección, contacto, principal, si sirve ventas, ubicación de entrada, centro de coste, compartir, bloquear, baja y eliminar.
  Ubicaciones con pasillo, estantería, altura y hueco, tipo, lo que aguantan y su puesto en el recorrido, creadas de muchas en muchas, con
  etiquetas de código de barras y lo que hay en cada una. Lo bloqueado y lo que está en cuarentena ya no se sirve, y las ventas no admiten un
  almacén que no existe, bloqueado o que no sirve (antes se ignoraba). Migración `AlmacenesCompletos`. Ver `docs/modulos/inventario.md`.
- **AL2 Lotes** ✅ — página **Lotes** con lo que hay de cada uno, lo que vale y si se puede servir; ficha con sus existencias, movimientos y
  bloqueos. **Cuarentena, bloqueo y retirada** de uno o varios, con motivo, fecha y resultado: lo bloqueado ni se sirve, ni se reserva, ni se
  fabrica con ello. **Trazabilidad** del proveedor al cliente pasando por lo fabricado, con el contacto de cada cliente, el balance del lote y
  «Bloquear las existencias», en PDF y CSV. Corregido: el abono de una factura hecha desde un pedido ya entregado devolvía la mercancía sin su
  lote. Migración `BloqueoDeLotes`. Ver `docs/modulos/lotes-caducidad.md`.
- **AL3 Documentos de almacén** ✅ — **Entradas y salidas**: entradas, salidas, consumos y regularizaciones de varias líneas, con motivo,
  número por tipo y año, borrador, registro todo o nada, anulación que lo devuelve a su sitio e impreso para firmar (justificante de baja en
  mermas, caducados, roturas y robos). **Dar de baja lotes caducados** o lo que queda de un lote desde su ficha. Maestro de **motivos** y página
  con **todos los movimientos**, que ahora dicen quién los hizo y de qué documento salen. Migración `DocumentosDeAlmacen`. Ver
  `docs/modulos/inventario.md`.
- **AL4 Traspasos con documento** ✅ — **Traspasos** entre almacenes con número, transportista, bultos, peso y albarán para firmar. Se envían y se
  reciben aparte, en una o varias veces: mientras tanto la mercancía está en el almacén de tránsito, que se crea solo. Al recibir se dice qué
  pasa con lo que no llega (sigue en camino, se da de baja o vuelve). También en el momento, y entre ubicaciones de un almacén. La Reposición
  prepara los traspasos en borrador y cuenta lo que está en camino. Migración `TraspasosConDocumento`. Ver `docs/modulos/inventario.md`.
- **AL5 Reservas y existencias** ✅ — página **Reservas**: a la de un pedido se le da un lote o un sitio concreto, que ya no se lleva nadie más; a mano se
  reserva para un cliente y hasta un día, y se entrega con su salida de almacén. Dice cuáles han vencido y cuáles se han quedado sin mercancía.
  **Stock** se ve por artículo, por almacén o por ubicación y lote, con lo reservado, lo disponible, lo que va a entrar y a salir, lo que quedará y su
  valor, en PDF y hoja de cálculo. La ficha del artículo dice qué documentos lo moverán y cómo irá quedando. Corregido: servir a mano la reserva de un
  pedido sacaba la mercancía dos veces, y facturar un pedido sin albarán no sacaba el lote reservado; un pedido con almacén reservaba de otros. Migración
  `ReservasCompletas`. Ver `docs/modulos/inventario.md`.
- **AL6a Recuentos completos** ✅ — página **Recuentos**: numerados, de todo el almacén o de una zona, unas ubicaciones, familias, artículos o los que
  hace más que no se cuentan, y también de un día pasado. Se cuenta a ciegas o viéndolo, con el teclado, con el lector o con la hoja impresa, y entre
  varias personas; lo que aparece se añade. Se revisan las diferencias con su valor, se manda contar otra vez lo que no convence, y se regulariza con un
  documento que se puede anular. Migración `RecuentosCompletos`. Ver `docs/modulos/inventario.md`.
- **AL6b Valoración e informes de almacén** ✅ — pestaña **Kardex** en la ficha del artículo, con el coste de cada movimiento y lo que va quedando en cantidad
  y en valor. En Almacén → Análisis, **Valoración** hoy o a cualquier fecha (por artículo, almacén, ubicación y lote o familia), **Entradas y salidas por
  periodo** en cantidad o en euros, y **Rotación** con lo que lleva parado, en PDF y hoja de cálculo. Lo que está en **negativo** se deja a cero con una
  regularización preparada. Lo **fabricado** entra a lo que cuestan sus componentes más los otros costes, y un almacén puede llevar su **cuenta de
  existencias**. Corregido: «Rotación de stock» de Informes podía salir vacío. Migraciones `CuentaDeAlmacen` y `CosteDeLoFabricado`. Ver
  `docs/modulos/inventario.md`. Con esto queda cerrado el módulo de **Almacén**.
- **V1a1 Albaranes de venta** ✅ — página **Albaranes** con su ficha: precio, descuento e IVA propios en cada línea, que se pueden cambiar mientras no se
  facturen; estados (sin precio, sin facturar, facturado en parte, facturado, cerrado sin factura y anulado); anulación que devuelve la mercancía a su lote y
  la vuelve a reservar para el pedido. **Una factura con varios albaranes** del mismo cliente, o con una parte de ellos, que dice con cuál se entregó cada
  línea. Se imprimen y se envían con precios si el cliente los quiere así. Los albaranes, pedidos, facturas y cartas de porte se enlazan entre sí, y lo servido
  sin facturar del riesgo es lo de cada albarán a su precio. Migraciones `AlbaranesConPrecioYEstado` y `AlbaranValoradoDelCliente`. Ver `docs/modulos/ventas.md`.
- **V1a2 Albarán nuevo y recuperar líneas** ✅ — se hace un albarán directamente, con artículos sueltos, líneas sin artículo o **líneas recuperadas de varios
  pedidos y presupuestos** del cliente, eligiendo cuánto de cada una, y con el botón «Entregar» desde un pedido o un presupuesto. En cada línea se elige el
  **lote** o se deja el que toque. En el ya hecho se cambian **cantidades, lotes, almacén y día**, y se añaden y quitan líneas: en el almacén solo se mueve la
  diferencia. El albarán dice siempre de qué almacén salió, y lo que no viene de un pedido cuenta en el límite de riesgo. Migración `AlbaranDirecto`. Ver
  `docs/modulos/ventas.md`.
- **V1b1 Facturar en bloque** ✅ — página **Facturar en bloque**: propone las facturas de todos los albaranes pendientes según la **ficha de cada cliente** (cada mes,
  quincena, semana o día; todo junto, por dirección, por pedido, por referencia o por albarán), con sus importes, vencimientos y avisos, y emite las marcadas. Nunca junta
  meses ni comerciales distintos. Una que falla no frena a las demás, y si algo ha cambiado desde que se enseñó no se emite. Varias facturas se **imprimen en un solo
  PDF** y se **envían por correo** a sus clientes, también desde la lista de facturas. Las periódicas también van cada una por su cuenta. Migración
  `FacturacionDelCliente`. Ver `docs/modulos/ventas.md`.
- **V1b2 IVA por fecha de entrega** ✅ — el IVA de una venta va en el periodo en que se **entrega**, no en el de la factura: 303, 390, 347, 349, IGIC, libro de
  expedidas (que enseña las dos fechas) y SII; el 130, por el día de la operación. Las entregas a otros países de la Unión se devengan con la factura o el 15
  del mes siguiente, y las rectificativas cuando se hacen. El 303 explica qué facturas entran o salen del trimestre por su entrega, y al facturar algo de un
  trimestre ya declarado se avisa. VeriFactu y Facturae llevan la fecha de operación, y el SII ya no envía facturas anuladas. Las facturas anteriores toman su
  fecha al actualizar: los periodos pasados pueden dar otra cifra. Migración `FechaDeDevengo`. Ver `docs/modulos/informes.md`.
- **V1b3 Entregar pedidos en bloque** ✅ — página **Entregar pedidos en bloque**: reparte lo que hay en el almacén entre los pedidos pendientes, por su **día de
  entrega** (dato nuevo del pedido), y enseña los albaranes que saldrían con lo que falta de cada uno. Se entrega lo que haya, solo los completos o todo; un albarán
  por pedido o uno por cliente y dirección. Al bajar una cantidad o dejar fuera un pedido, lo que se libera pasa a los siguientes. Una entrega que falla no frena a las
  demás. Los albaranes se **imprimen en un solo PDF** y se **envían por correo**, también desde su lista. Migración `FechaEntregaPedido`. Ver `docs/modulos/ventas.md`.
- **V1b5 Albarán y factura por pedido, y traza** ✅ — la ficha del cliente dice si quiere **un albarán por pedido**, todo junto o le da igual, y lo cumplen la entrega
  en bloque y el aviso del albarán a mano. Al facturar unos albaranes se elige si salen en **una factura o en varias** (por pedido, por número del cliente, por
  dirección…) viéndolas antes. El pedido lleva el **número de pedido del cliente**, que pasa al albarán, a cada línea de la factura, a los PDF y a la factura
  electrónica, y se busca por él. Presupuesto, pedido, albarán, carta de porte y factura enseñan la **cadena entera de documentos** con sus enlaces, también los
  anulados. Migraciones `AlbaranesPorPedido` y `TrazaPedidoEnFactura`. Ver `docs/modulos/ventas.md`.
- **V1b4 Una carta de porte para todo el reparto** ✅ — una carta (y un solo **DeCA**) lleva varios **envíos**, cada uno con su destinatario, su destino, su
  mercancía y su recibí. Sale de los albaranes que se marquen y de las **facturas que se entregan sin albarán**, desde la lista de cartas, la de albaranes, la
  entrega en bloque o la factura; los envíos se ordenan, se quitan y se añaden. Si los documentos llevan transportistas, vehículos o conductores distintos,
  avisa. El lugar de carga es el **almacén** del que salió, y el peso y el ADR se suman de todo el vehículo. Lo que va en una carta no se anula sin sacarlo de
  ella. Migración `EnviosCartaPorte`. Ver `docs/carta-de-porte.md`.
- **Impresos sin el azul** ✅ — todos los impresos comparten un aspecto sobrio, en negro y grises, y solo llevan color si la empresa lo elige (en su nombre, el
  número, las rayas principales y el total). El **QR tributario** va arriba y en el centro, con la medida que pide la Orden. Las páginas van numeradas y desde la
  segunda la cabecera es un renglón. El presupuesto y el pedido llevan el NIF y el domicilio del cliente, y el pedido sus conceptos adicionales uno a uno (antes el total
  los sumaba sin decirlos). El logotipo se elige también en la pantalla nueva de la empresa. El ticket que la caja manda directo a la
  impresora salía sin el QR tributario, obligatorio: ahora lo lleva, igual que su PDF. Migración `ImpresosSinColorImpuesto`. Ver
  `docs/modulos/documentos.md`.
- **V1c Conceptos adicionales en el precio de la mercancía** ✅ — portes, seguro, ecotasa, envases, comisión o descuentos en presupuesto, pedido, albarán y factura: por
  importe, tanto por ciento, kilo, unidad, bulto o palé, y cada uno **aparte**, **dentro del precio** o **solo como coste**. Se reparten al céntimo por importe, kilos, unidades o
  bultos y pasan de un documento a otro sin volver a ponerse. La pantalla los calcula mientras se escribe y dice en cuánto queda cada línea. Los que la empresa aplica
  siempre tienen su página, **Conceptos adicionales**, para todos los clientes, los de un tipo o uno. Hasta ahora solo los admitían el pedido y la factura, siempre aparte.
  Migración `CargosEnElPrecio`. Ver `docs/modulos/conceptos-adicionales.md`.
- **Varias personas a la vez** ✅ — cada número y cada código se da por turno: dos altas a la vez ya no chocan (error 500) ni se llevan el mismo número, que en
  presupuestos y albaranes de compra podía pasar sin avisar. Tampoco se recibe o se factura dos veces el mismo pedido de compra, ni va el mismo recibo en dos
  remesas, ni se liquida dos veces una comisión o se cierra dos veces un ejercicio. Lo que nadie ha previsto se explica con una referencia en lugar de un error
  vacío, y `/swagger` vuelve a abrirse. Ver «Varias personas a la vez» en `docs/diseno-tecnico-funcional.md`.
- **V2a Pedido de venta a página completa** ✅ — toda su cabecera (quién lo pide y por dónde, urgente, forma de pago propia, notas internas), se cambia mientras quede algo por
  facturar y lo reservado le sigue, se confirma al guardarlo, se da por servido lo que ya no se entrega y se puede volver a abrir. Impreso y pantalla con impuestos. La forma de pago del
  pedido llega al albarán y a la factura. Lista nueva con lo que falta por servir y por facturar. El asunto de los correos dice el número del documento, no el nombre del fichero. Migración
  `PedidoVentaCompleto`. Ver `docs/modulos/ventas.md`. Además, 8 pruebas con fechas escritas a mano que habrían dejado de pasar el 1 de enero de 2027.
- **V2b1 Presupuesto a página completa** ✅ — toda su cabecera (a la atención de quién, plazo de entrega, forma de pago, envío, notas internas), y dice en qué está: borrador,
  **enviado**, **caducado**, rechazado con su motivo, o en qué acabó. Lo que ya tiene el cliente no se cambia: se hace **otra versión** con el mismo número. Un solo botón **Aceptar**
  pregunta si se hace un pedido, un albarán o la factura. Avisa de los que van a caducar y de los que el cliente tiene sin contestar, se copia con los precios de hoy, y sus totales
  llevan los impuestos y el recargo. Los días que vale son un ajuste de la empresa. El portal ya no enseña los borradores. Repetir un pedido vuelve a llevar sus conceptos adicionales, que se
  perdían. Migración `PresupuestoCompleto`. Ver `docs/modulos/ventas.md`.
- **V2b2 Presupuestos que se aceptan por partes** ✅ — un pedido puede llevar líneas de **uno o varios presupuestos** del cliente, eligiendo cuánto de cada una, a los precios que se ofrecieron y
  con sus cargos; y un presupuesto se puede repartir en varios pedidos y albaranes. La ficha dice qué va en pedidos, qué se ha entregado y qué falta; lo que falta se pide, se entrega o se
  **da por cerrado** con su motivo. Bajar o cancelar el pedido se lo devuelve al presupuesto. Migración `PresupuestoPorPartes`. Ver `docs/modulos/ventas.md`.
- **V2c1 La factura a página completa** ✅ — se abre entera, con pestañas: qué se factura y de qué albarán y pedido sale, vencimientos y cobros, entrega, documentos relacionados,
  registro fiscal con su huella y su QR, y notas. De una factura emitida se pueden cambiar los **vencimientos**, la **forma de pago**, la **cuenta** en la que ingresa el cliente, su
  referencia y las notas internas, sin tocar lo declarado; lo que ya va en una remesa se queda como está. La cuenta sale en el PDF y en la factura electrónica, que lleva también cada
  vencimiento. Se anota cuándo se envió y a quién. La lista se filtra en el servidor y dice lo que falta por cobrar, qué ha vencido y qué está sin enviar. Migración `GestionFactura`.
  Ver «La factura en pantalla» en `docs/modulos/facturacion.md`.
- **V2c2 La factura nueva a página completa** ✅ — en la misma factura caben líneas de **varios albaranes, pedidos y presupuestos** del cliente y otras nuevas, eligiendo cuánto de cada una.
  Lleva toda la cabecera, los **vencimientos a mano**, la cuenta de cobro, el envío y los cargos, y enseña a cada cambio cómo quedará: totales, impuestos, serie, avisos y lo que impide emitirla.
  Un presupuesto se puede facturar por partes. Copiar una factura anulada recupera sus líneas de los mismos documentos. Sustituye a la ventana de antes. Migración
  `LineasFacturaDePresupuesto`. Ver «Hacer una factura nueva» en `docs/modulos/facturacion.md`.
- **V2d1 Se entrega a uno y se factura a otro** ✅ — en la ficha del cliente se dice a quién **se factura** lo que recibe (la central de una cadena, por ejemplo), y se puede cambiar en cada
  presupuesto, pedido y albarán. Los precios y la entrega son del que recibe; el IVA, la forma de pago y el riesgo, del que paga. En una factura caben los albaranes de varias tiendas, y cada
  línea dice cuál la recibió. Se importa con los clientes. Migraciones `ClienteSeFacturaA` y `FacturarAOtroCliente`. Ver `docs/modulos/ventas.md`.
- **V2d2a Los tipos de cambio** ✅ — la pantalla Divisas solo dejaba mirarlos: ahora se ponen, se corrigen y se quitan, por un euro o por una unidad, y se **traen del Banco Central Europeo**
  (los últimos noventa días, sin tocar los puestos a mano). Avisa si uno parece puesto al revés. El catálogo pasa de 15 a 41 divisas. Migración `OrigenYPrecisionDelCambio`. Ver
  `docs/modulos/divisas.md`.
- **V2d2b Los documentos de venta en la moneda del cliente** ✅ — presupuesto, pedido, albarán y factura en dólares, libras o la que se ponga en su ficha, al cambio del día o al **acordado** con él,
  que pasa de uno a otro hasta la factura. Los precios y los cargos se convierten solos, y una tarifa en esa moneda da los suyos exactos. El impreso lleva el contravalor en euros, y lo que se declara
  y se contabiliza va en euros. Las listas suman en euros y enseñan también el importe en la otra. El portal, en la moneda del cliente. Migraciones `MonedaDelCliente` y
  `MonedaDeLosDocumentosDeVenta`. Ver «En la moneda del cliente» en `docs/modulos/ventas.md`.
- **V2d2c Cobrar en la moneda del cliente** ✅ — en el cobro se escribe lo que ha pagado en su moneda y los euros que han entrado en el banco; la factura se salda por lo pagado y lo que entra de más o de
  menos es la **diferencia de cambio**. Lo pendiente se ve en su moneda en la factura, la lista, la cartera y el portal. **Tesorería › Diferencias de cambio** da las de un periodo con su cuenta (768/668).
  El cierre de caja y la proyección cuentan los euros que han entrado. Migración `CobrosEnDivisa`. Ver «Cobros en otra moneda» en `docs/modulos/tesoreria.md`.
- **V2d4 El cliente de fuera, con su identificación fiscal en la factura** ✅ — hasta ahora la factura a un cliente europeo con solo NIF-IVA salía sin ningún número. Ahora la factura, el ticket, la
  rectificativa, el albarán, la carta de porte y los listados llevan el que toca (en una entrega intracomunitaria, siempre el NIF-IVA, también el de la empresa), y VERI*FACTU, el SII y Facturae lo declaran
  como lo que es: NIF, NIF-IVA (02) o documento de su país (04), con el país en código ISO. Si falta, se avisa al emitir. Se busca a un cliente o proveedor también por su NIF-IVA, y cuenta como NIF donde es
  obligatorio. Ver F4b en `docs/modulos/facturacion.md`.
- **V2d3 Los documentos, en el idioma del cliente** ✅ — en su ficha se dice si los recibe en inglés, francés, alemán, italiano o portugués, y así salen el presupuesto, el pedido, el albarán, la factura
  y sus correos: los textos, los números, las fechas y el país. Los artículos, las formas de pago y los cargos llevan su nombre en cada idioma (también al importar), y la factura se queda con los que
  tenía. Siempre se puede sacar en español. A quien paga desde fuera se le dan el banco y el BIC. De paso, la factura, el presupuesto y el ticket enseñan las cantidades con sus tres decimales, que
  salían redondeadas a dos. Migraciones `IdiomaDelCliente`, `NombreDelArticuloEnIdiomas`, `FormaPagoEnIdiomas` e `IdiomaDeLosDocumentos`. Ver `docs/modulos/idiomas-documentos.md`.
- **V3b Lo que un cliente tiene a favor** ✅ — una factura cobrada que luego se rectifica a menos dejaba dinero del cliente sin forma de saldarlo. Ahora sale como **A favor del cliente** en la factura, la
  lista, la cartera y su portal, y se le **devuelve** o se **descuenta de otras facturas** que tenga por pagar, entero o por partes. El descuento no pasa por caja, se puede deshacer y respeta lo que ya va en una
  remesa. La conciliación reconoce la devolución en el extracto y la previsión la cuenta como dinero que sale. Migración `CompensacionDeFacturas`. Ver «Lo que el cliente tiene a favor» en
  `docs/modulos/tesoreria.md`.
- **V3a1 Las rectificativas dicen por qué, con qué clave y en cuánto corrigen** ✅ — al rectificar se elige la **causa** (devolución, descuento posterior, IVA mal aplicado, datos del cliente…) y con ella
  la clave de Hacienda (R1, R4 o R5) y el trimestre en que se declara la diferencia. El impreso lleva el **importe de la rectificación**, que es obligatorio y faltaba; VERI*FACTU, el SII, la
  factura electrónica y el 349 dicen a qué factura corrige y cuánto. **Cada venta se queda en su mes**: antes, rectificar una factura de un trimestre ya declarado lo cambiaba y se llevaba la venta
  al mes de la rectificativa. Se respeta el cierre de periodo, y se avisa de los cuatro años y de lo que toca regularizar en un trimestre presentado. También se corrigen desde la pantalla los
  tickets y las propias rectificativas. Migración `CausaYTipoDeLasRectificativas`. Ver «Rectificativas» en `docs/modulos/facturacion.md`.
- **V3a2 Rectificar solo lo que cambia, y varias facturas a la vez** ✅ — hasta ahora corregir una línea obligaba a hacer la factura entera otra vez. Ahora se dice cómo debe quedar cada línea y la
  rectificativa lleva **solo la diferencia**: la original sigue valiendo, con sus cobros, y lo que baja se descuenta de lo que falte por cobrar o queda a favor del cliente. Una sola puede corregir **varias facturas**
  (un rápel del trimestre, en euros o en %), con lo que le toca a cada una en el impreso, en VERI*FACTU, el SII, la factura electrónica y el 349. Se añaden artículos que faltaban, se dice si la mercancía
  vuelve, y ninguna factura puede quedar en negativo, ni con uno de sus IVA. Rectificar tiene **pantalla propia**, con la vista previa de cómo sale. Migración `LoQueCorrigeCadaRectificativa`. Ver
  «Rectificativas» en `docs/modulos/facturacion.md`.
- **V3c El IVA de las facturas que no se cobran** ✅ — la pantalla **IVA de impagados** dice de qué facturas se puede recuperar el IVA que ya se ingresó, hasta cuándo y qué falta (reclamarla, esperar, el
  certificado de un ente público), por concurso del cliente (R2) o por incobrable (R3). Se eligen y sale la rectificativa: el cliente sigue debiendo la base y solo deja de deber el impuesto, en su factura, en el
  asiento y en el 303. Después recuerda lo que queda (mandársela, comunicárselo a Hacienda con el modelo 952) y, si hay un acuerdo o el concurso se concluye, lo vuelve a repercutir. La ficha del cliente lleva
  su concurso y si es un particular o está vinculado. Migraciones `DatosDeImpagoDelCliente` e `IvaDeImpagados`. Ver `docs/modulos/iva-impagados.md`.
- **V3d Las devoluciones de los clientes** ✅ — lo que un cliente trae de vuelta tiene su documento: se busca por él o por el albarán, la factura o el ticket, y se dice cuánto vuelve de cada cosa, de qué lote, por
  qué y adónde va (a la venta, a revisar o no vuelve). Se puede anunciar antes de que llegue. Lo que no estaba facturado se descuenta del albarán; lo demás se **abona** con su rectificativa, que se ve antes de
  emitirla, entera o por partes y con los gastos que se le descuenten. Los motivos son un maestro propio. Justificante y correo en el idioma del cliente, lista en PDF y en hoja de cálculo, y su sitio en la traza.
  Migración `DevolucionesDeVenta`. Ver `docs/modulos/devoluciones-venta.md`.
- **V3e Las reclamaciones de los clientes** ✅ — lo que un cliente dice que no está bien se apunta con lo que reclama de cada albarán, factura o ticket, quién lo lleva y para cuándo hay que contestarle. Se le da la
  razón, en todo o en parte, o no, y se le compensa con un **abono** (una rectificativa, o un descuento en el albarán si aún no se ha facturado), una **reposición** (un albarán que no se factura) o una
  **devolución**. Lleva su seguimiento, fotos y documentos, aviso a quien la lleva, acuse de recibo y respuesta en el idioma del cliente, y un resumen por motivo, cliente, artículo, persona o mes. Migración
  `ReclamacionesDeVenta`. Ver `docs/modulos/reclamaciones-venta.md`.
- **V4a Las facturas periódicas, enteras** ✅ — antes eran un nombre, un cliente y unas líneas. Ahora llevan toda la cabecera de una factura, el **periodo** que facturan (impreso y en la factura electrónica), textos
  que cambian solos («Mantenimiento de {mes}», «Cuota {n} de {total}»), número de cuotas, precios fijos con **revisión anual** o los del día, envío por correo y quién responde de ellas. Se ve cómo saldrá la próxima y el
  calendario antes de guardar, y después las facturas que han salido y el historial. Se saltan, se adelantan, se pausan y se revisan varias a la vez. **Arreglado**: los periodos que no podían facturarse se perdían sin decir
  nada, y la factura y el avance de la fecha se guardaban por separado. Ahora van juntos y lo que no sale queda como «sin facturar», con su motivo y un aviso. Las fichas abiertas en la interfaz clásica ya no tienen enlaces
  que metían la aplicación entera en su recuadro. Migración `FacturasPeriodicasCompletas`. Ver `docs/modulos/facturas-periodicas.md`.
- **V4b1 El puesto de venta (TPV), de nuevo** ✅ — en React, con ratón, dedo o teclado y lector: los más vendidos, familias, precio de la tarifa del cliente, existencias, descuentos y conceptos sueltos. Se cobra de **varias maneras a la
  vez** con su cambio, un cliente conocido puede **dejar a deber** (y cuenta en su riesgo) y se da **ticket o factura completa** ya cobrada. Dice cuándo la ley obliga a hacer factura. Hay **tickets a medias** para todos los puestos, últimas
  ventas para volver a imprimir o mandar, y el papel sale solo de la impresora. **Arreglado**: el número se pedía antes de comprobar el tope y dejaba huecos en la serie; el ticket no miraba el riesgo ni los bloqueos, no llevaba comercial y sumaba
  con el IVA fuera, a veces con un céntimo de diferencia con la etiqueta; y los tickets no se podían cerrar por periodo. Desaparece el TPV de la interfaz clásica, que abre este. Migración `VentaEnMostrador`. Ver
  `docs/modulos/puesto-de-venta.md`.
- **V4b2 Cajas** ✅ — cada caja del mostrador se abre con el cambio que hay, se apuntan las **entradas y salidas** y se **cierra contando** billetes, monedas y lo demás. Dice lo que falta o sobra, lo que se retira y lo que queda, y se imprime en el
  papel de los tickets o en A4. Cada caja puede tener su almacén, su centro de coste, sus **series**, sus formas de pago, un aviso si hay mucho dinero y el arqueo **a ciegas**. También entran en ella los cobros de facturas y los pagos de
  gastos que se hagan allí. Hay listado de cierres (pantalla, PDF y hoja de cálculo) y se puede volver a abrir el último diciendo por qué. Además, **el límite legal del efectivo** (1.000 €): el mostrador no lo ofrece y en Cobros y Pagos avisa.
  Son opcionales: sin ninguna, todo sigue como estaba. Migraciones `CajasDelMostrador` y `TurnoDeCajaEnFactura`. Ver `docs/modulos/cajas.md`.
- **V4b3 Factura de un ticket y devoluciones en la caja** ✅ — quien se llevó un ticket vuelve a por su **factura**: de uno o de varios a la vez, dando de alta al cliente ahí mismo si hace falta. No vuelve a contar la venta ni el IVA, y el 347, las
  ventas por cliente y el riesgo pasan a quien la tiene. Lo que se corrige después se corrige en el ticket y sale sola la factura que se lo dice al cliente. **Devolver** en la caja mete la mercancía en el almacén, hace el abono y da el dinero, de
  una vez, descontando lo que aún debiera; a un cliente conocido se le puede dejar a favor. Las últimas ventas se buscan por número, por cliente o leyendo el QR del ticket. Migración `FacturaACambioDeTickets`. Ver `docs/modulos/puesto-de-venta.md`.
- **V4c1 Importes que se declaran en VeriFactu y en el SII** ✅ — una factura con retención declaraba lo que paga el cliente (con el IRPF ya restado) y una
  con recargo de equivalencia no sumaba el recargo a la cuota. Ahora el registro, su huella, el QR y el SII llevan la base más el IVA y el recargo.
  Los registros ya hechos no se tocan: siguen mostrando lo que declararon. Una rectificativa por diferencias lleva también el recargo que devuelve.
  Migración `ImporteDeclaradoEnVerifactu`. Tests: `VerifactuTests` y `VerifactuXmlEndpointsTests`.
- **V4c2 Acreedor, cuenta y comisión de los cargos** ✅ — en cada concepto adicional se dice a qué **proveedor** se lo paga la empresa, en qué **cuenta** va su línea y si
  cuenta para la **comisión** del comercial. El cliente no lo ve. Pasa del presupuesto a la factura y llega al asiento y a la comisión. **Conceptos por acreedor** (Ventas ›
  Análisis) junta lo que se debe a cada uno por lo facturado y por lo entregado sin facturar. Además se pueden **guardar cargos para elegirlos** en un documento, sin que se
  pongan solos. Un proveedor que solo sale en un cargo ya no se puede eliminar, aunque vaya dentro del precio o en una periódica. Migraciones `DetalleDeLosCargos`
  (Facturación) y `UsoEnListas` (Organización). Ver `docs/modulos/conceptos-adicionales.md`.
- **V4c3 Suplidos** ✅ — lo que se paga por cuenta del cliente (tasas, un mensajero) va en la factura sin IVA, sin retención y sin comisión, con su justificante. Suma en lo que se paga, no en lo que se declara. **Arreglado**: el total de la
  factura electrónica no restaba la retención de IRPF. Migraciones `Suplidos` (Facturación) y `SuplidosDelDocumento` (Contabilidad). Ver `docs/modulos/conceptos-adicionales.md`.
- **V4d Series y numeración** ✅ — cada serie lleva su propia cuenta, con nombre, primer número y si empieza cada año; se dan de alta, se cambian y se dan de baja, y se ve quién usa cada una. Los trece documentos que se numeran van igual, y
  se puede elegir la serie en todos. Manda la elegida, luego la del cliente o proveedor, la del centro y la general. El **repaso** dice los números que faltan, los repetidos y las fechas desordenadas. **Arreglado**: el número se tomaba antes de
  guardar y un fallo dejaba un hueco; los pedidos y albaranes compartían la cuenta entre series y salían a saltos; y los pedidos de compra repetían el «1» con cada proveedor. Al actualizar, ningún documento cambia de número. Migraciones
  `SeriesConSuCuenta`, `NumerosPorSerie`, `NumerosPorSerieEnCompras` y `NumeroDelDocumentoExpedido`. Ver `docs/modulos/numeracion-series.md`.
- **V4e Cierre de periodos** ✅ — su propia pantalla, con todos los documentos a la vez, quién cerró y quién abrió, y lo que queda a medias antes de cerrar. **Arreglado**: la fecha de cierre de los albaranes de venta y de compra se
  guardaba, pero nadie la miraba, y una factura o un ticket de un periodo cerrado se podían anular. Migración `CierreConQuienLoHizo`. Ver `docs/modulos/parametros.md`.
- **Nombres y textos profesionales** ✅ — «Cargos y abonos» pasa a llamarse **«Conceptos adicionales»**, con tipo *Incremento* o *Descuento* y repercusión *Línea aparte*, *Incluido en el precio*, *Solo coste interno* o
  *Suplido*. Todas las pantallas, los mensajes del servidor, los listados y los impresos usan términos de gestión: los títulos son nombres («Destino», «Pendiente»), no frases, y se han quitado las notas que solo explicaban la pantalla.
  Los códigos de error, los valores de la API y las rutas no cambian. Dos pruebas (`vocabulario.test.ts` y `VocabularioTests`) impiden que vuelvan.
- **Conceptos adicionales por línea** ✅ — además de los de todo el documento, cada línea del presupuesto, el pedido, el albarán, la factura y la factura periódica puede llevar los suyos: se calculan sobre ella, van debajo en la pantalla, en
  la factura y en los impresos, con su IVA, su cuenta y su comisión, y pasan con ella de un documento a otro. **Arreglado**: el descuento de una sola línea rebajaba en el asiento la cuenta de los demás artículos. Migración `ConceptosPorLinea`.
  Ver `docs/modulos/conceptos-adicionales.md`.
- **V5a · Documentos de venta pendientes** ✅ — presupuestos sin respuesta o caducados, líneas de pedido por servir con las existencias que las cubren y albaranes por facturar con su plazo legal; filtros,
  agrupación con subtotales, PDF, hoja de cálculo y acciones con varios (entregar, facturar, enviar, imprimir, modificar la validez, rechazar y cerrar). Varios presupuestos o pedidos en un PDF. Ver `modulos/ventas.md`.
- **V5b · Análisis de ventas** ✅ — informe que se compone con los datos de facturación, albaranes, pedidos, presupuestos y devoluciones: dimensiones, medidas, columnas, filtros, comparación con el año o el periodo
  anterior, participación, ABC y gráfico; 35 informes predefinidos, informes guardados, paso del total a sus documentos, PDF, Excel y CSV. **Arreglado** en los informes anteriores: el embudo daba 0 € en los albaranes y no
  convertía la divisa; los conceptos de línea salían como artículos, y una factura sustituida se restaba a otro cliente. Ver `modulos/informes.md`.
- **V5c · VERI\*FACTU** ✅ — el registro de cada factura se genera en el formato oficial de la AEAT, con su clave de régimen y su calificación, y se remite con el certificado de la empresa: cola en orden, espera entre
  envíos, reintentos, respuesta de cada registro, subsanación de los rechazados, aviso permanente, entorno de pruebas y de producción, y comprobación de la cadena. **Arreglado**: el fichero anterior no cumplía el esquema de
  la AEAT. Falta la prueba con la AEAT real, que requiere un certificado, y el NIF del fabricante. Migraciones `RegistrosDeFacturacion`, `ClavesDeDeclaracion` y `RemisionVerifactu`. Ver `modulos/verifactu.md`.
- **Diseñador de impresos** ✅ — los documentos se modifican en pantalla (bloques, campos, fórmulas, condiciones, imágenes) con la vista previa real, y cada diseño se asigna a la empresa, a una serie o a un
  cliente. Ver `modulos/disenos-impresos.md`.
- **Compras** ✅ (C1–C9) — pedido, albarán, factura y devolución a página completa; rectificativas recibidas; importaciones con su DUA e intracomunitarias; conceptos adicionales con su acreedor; solicitudes, peticiones
  de oferta, aprobaciones por niveles y buzón de facturas; documentos pendientes y análisis de compras; adjuntos y avisos por correo. Ver `modulos/compras.md`, `gastos.md`, `aprobaciones.md` y `recepcion.md`.
- **Tesorería** (en curso) — **TS1** ✅: la cuenta bancaria y la caja completas, con su cuenta contable propia, lo pactado con la entidad y el saldo calculado. **TS2** ✅: cobros, pagos, traspasos y movimientos directos
  como documento numerado, de varios vencimientos, con sus gastos, su asiento, su anulación y su justificante; cartera con selección múltiple y extracto de cada cuenta. **Arreglado**: con solo el permiso de cobros se
  podía deshacer un pago. **TS3** ✅: remesas de adeudos al cobro y al descuento, con presentación, anticipo, cobro por día de cargo, comisiones o factura del banco, devoluciones con su código y sus gastos (reclamables
  al cliente), fichero de devoluciones, asientos e impreso. Migraciones `CuentasBancariasCompletas`, `OperacionesDeTesoreria`, `ContabilizarTesoreria`, `SeriesDeTesoreria` y `RemesasDeCobroCompletas`. Ver
  `modulos/tesoreria.md`.
- Queda como mejora descontar lo devuelto en la siguiente factura en lugar de con una rectificativa (RD 1619/2012, art. 15.2).

Futuro marcado: Estilo 2 contable (mayor 430 + auxiliares en motor de asientos).

## Recordatorios de proceso

- Un módulo terminado por completo antes del siguiente (dominio · API · persistencia ·
  tests unitarios · tests integración · documentación).
- `Resultado`/`Error` (Validacion→400, NoEncontrado→404, Conflicto→409). Multiempresa.
- Compilación estricta `TreatWarningsAsErrors`.
- La interfaz React compilada (`src/AlxorCore.Api/wwwroot/app`) está en el repositorio y el
  instalador de Windows no la compila: en cada incremento que toque `frontend/` se ejecuta
  `npm run build` y se sube el resultado. (Hasta D13(a) estaba sin recompilar desde antes del
  Bloque 0, así que los arreglos de React de B0-1, B0-11, B0-12, B0-13 y B0-17 no llegaban a quien
  instalaba con `instalar.ps1`.)
- Para no disparar compactaciones: ficheros grandes (esquemas, dumps) van a disco, no
  al chat; se leen desde el scratchpad.
