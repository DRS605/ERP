# Módulo Informes

Lecturas agregadas para el **panel principal**, los **libros de IVA** y la **exportación para la
gestoría**. No tiene persistencia: compone las consultas de Facturación, Gastos y Tesorería.

## Analizador universal de tablas (interfaz)

Toda la aplicación comparte un **grid de reporting** cliente (`gridReporte`) con el que cualquier
listado se puede analizar sin salir de la pantalla:

- **Columnas móviles y ocultables**: arrastra las cabeceras para reordenarlas y usa el menú
  **«Columnas»** para mostrar/ocultar cada una.
- **Agrupar + subtotales**: *Agrupar por* una columna de texto pinta un bloque por grupo con su
  **recuento** y su **subtotal**, más una fila de **total** al pie.
- **Agregado por columna**: en el menú de columnas, cada columna numérica elige su resumen —
  **Σ Suma, x̄ Media, № Contar, Mín o Máx** — que se aplica a subtotales y total.
- **Columnas calculadas (fórmulas)**: crea columnas nuevas con una expresión sobre las demás, p. ej.
  `[Base] * 0,21` o `[Total] − [Pagado]`. Admite `+ − * / ( )` y referencias `[Columna]` (por su
  título). Se evalúa con un intérprete propio **sin `eval`**; las referencias inexistentes o la
  sintaxis inválida se rechazan al crearla.
- **Filtro por columna** y **exportación CSV** (formato español, separador `;`).
- **Memoria por pantalla**: el orden, las columnas ocultas, la agrupación, los agregados y las
  fórmulas se recuerdan en el navegador (`localStorage`) para cada tabla.

En los listados que no usan el grid directamente, el botón **«Analizar»** de la barra de la tabla la
abre en este grid conservando el HTML original de cada celda (etiquetas de estado, enlaces y
**botones de acción** de la fila), de modo que el análisis no rompe la operativa.

### Vistas de informe guardadas (por usuario y plantillas de empresa)

Cualquier disposición del grid se puede **guardar como vista** con nombre desde el botón
**«Vistas»**. Una vista guarda la configuración completa (columnas visibles y su orden, agrupación,
agregados por columna, columnas calculadas, ordenación y filtros) y se recuerda en **servidor**, de
modo que acompaña al usuario entre equipos y navegadores.

- **Privada**: solo la ve quien la crea. Puede marcarse una como **predeterminada** de esa pantalla.
- **Plantilla de empresa**: al **compartir** una vista, pasa a ser visible para todos los usuarios de
  la empresa. Publicar, editar o borrar plantillas de empresa requiere el permiso `empresa.ajustes`;
  las vistas privadas las gestiona su propietario.

Las vistas pertenecen al grupo (holding) y se acotan a la empresa activa (aislamiento multiempresa).

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/informes/vistas?pantalla=` | permiso `informe.leer` | Vistas visibles para el usuario (propias + plantillas de empresa). |
| `POST` | `/informes/vistas` | permiso `informe.leer` | Guarda una vista (privada; `compartir` requiere `empresa.ajustes`). |
| `PUT` | `/informes/vistas/{id}` | permiso `informe.leer` | Actualiza nombre, disposición o marca de predeterminada. |
| `DELETE` | `/informes/vistas/{id}` | permiso `informe.leer` | Elimina una vista (propia, o plantilla con `empresa.ajustes`). |

### Impresión en PDF

El botón **«PDF»** del grid genera un **informe A4 apaisado** con la **plantilla de la empresa**
(logotipo, color corporativo, dirección y pie), reutilizando el mismo sistema que los documentos de
venta (QuestPDF). El PDF refleja lo que se está viendo: columnas visibles y su orden, alineación de
las numéricas, **agrupación con cabeceras y subtotales por grupo**, y la fila de **total** con el
agregado elegido por columna. Las páginas van numeradas. La impresión es una función del módulo
Documentos: la interfaz envía las celdas ya formateadas y el servidor sólo maqueta.

Con el botón **«✉»** el informe se **envía por correo** como PDF adjunto al destinatario que se
indique, aplicando la **identidad y la firma de la empresa** (remitente, responder-a y firma, vía
`CompositorCorreo`), igual que el envío de facturas y presupuestos. El transporte (SMTP) es el
configurado en el servidor; si no hay ninguno, el envío se registra en el log (stub de desarrollo).

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `POST` | `/informes/pdf` | permiso `datos.exportar` | Genera el PDF A4 del informe tabular recibido (título, columnas, filas, estilos de agrupación y totales). |
| `POST` | `/informes/pdf/email` | permiso `datos.exportar` | Genera el PDF del informe y lo envía por correo como adjunto (identidad y firma de la empresa). |

## Dashboard

`GET /informes/dashboard` devuelve: facturado y gastado del **mes en curso**, número de facturas del
mes, y **pendiente de cobro** / **pendiente de pago** (total de documentos menos lo liquidado en
Tesorería).

## A qué periodo va cada venta (V1b2)

El IVA de una venta es del día en que se **entrega**, no del de la factura (art. 75 de la Ley 37/1992). Cada factura guarda su
`FechaDevengo` (regla `DevengoIva`, en Facturación) y por ella van el **libro de expedidas**, el **303**, el **390**, el **347**, el **349**,
el **IGIC** y el **SII**. Lo entregado en marzo y facturado en abril se declara en el primer trimestre.

| Factura | Cuándo se devenga |
|---|---|
| Venta normal | El día de la operación (con varios albaranes, el del último) |
| Entrega exenta a otro país de la Unión | El día de la factura o, si se hace después, el 15 del mes siguiente al del envío (art. 75.Uno.8.º) |
| Periódica y ticket | El día de la factura |
| Rectificativa | El día en que se hace; si sube la cuota por un error, el de la original (art. 89.Cinco) |

- El **130** cuenta el ingreso el día de la operación.
- El 303 dice cuántas facturas con fecha de otro trimestre cuentan en este y cuántas de este cuentan en otro, con su cuota: es la
  diferencia con sumar las facturas por su fecha.
- Al emitir una factura cuyo IVA es de un trimestre **que ya se ha tenido que declarar** (hasta el 20 del mes siguiente; el cuarto, hasta el
  30 de enero) se avisa de que ese 303 o 420 hay que rectificarlo. También en la vista previa de *Facturar en bloque*.
- Los informes de ventas, las comisiones y el asiento siguen yendo por la fecha de la factura.

## Libros de IVA

`GET /informes/libro-iva?tipo=Repercutido|Soportado&desde=&hasta=` devuelve los asientos del periodo
con sus totales:

- **Repercutido**: a partir de las facturas emitidas (fecha, **fecha de operación** si es otra, número, cliente, NIF, base, cuota IVA). Las dos
  fechas las pide el art. 63.3 del Reglamento del IVA.
- **Soportado** (libro de facturas recibidas): a partir de los gastos (fecha, documento, **tipo de
  documento**, proveedor, NIF, base, **% de IVA o de compensación**, cuota IVA y **compensación REAGP**).
  El tipo de documento es *Factura*, *Recibo REAGP* (expedido por la empresa al agricultor), *Autofactura*
  o *Sin factura*. En una compra al agricultor del REAGP la cuota de IVA es 0 y el importe va en la
  columna de la compensación, que se totaliza aparte (`TotalCompensacion`): la compensación no es IVA
  soportado. La pantalla y el CSV del libro de recibidas llevan esas columnas.

> Simplificación del MVP: un asiento por documento con su base y cuota totales. El desglose por tipo
> de IVA dentro de un mismo documento es una mejora futura.

### IGIC (Canarias)

Lo facturado y lo comprado con tipos del IGIC no entra en el libro de IVA, el 303, el 390 ni el SII de la AEAT
(`ImpuestoIndirecto`). De una factura con los dos impuestos entra en cada sitio solo su parte.

- **Libro**: el mismo informe con `impuesto=IGIC` (también en CSV).
- **Liquidación**: `resumen-trimestral` y `declaracion-anual` devuelven `igic` (devengado, deducible y resultado; null si no hay
  operaciones) para preparar los modelos **420** y **425**. `GET /informes/igic/csv?anio=&trimestre=` lo descarga; sin
  trimestre, el año.
- React los agrupa en «Fiscal · Canarias», solo si la empresa tiene tipos del IGIC; la clásica enseña el bloque en el resumen
  trimestral cuando hay operaciones.

## Exportación para la gestoría

`GET /informes/libro-iva/csv?tipo=&desde=&hasta=` descarga el libro en **CSV** (separador `;`,
decimales con coma, formato español), listo para la gestoría. Requiere el permiso `datos.exportar`.

## Resúmenes fiscales trimestrales (303 y 130)

`GET /informes/resumen-trimestral?anio=&trimestre=1..4` calcula, a partir de las facturas emitidas y
los gastos, los dos modelos que un autónomo en estimación directa presenta cada trimestre. Es una
**ayuda informativa** para prepararlos con la gestoría, **no** un envío oficial a la AEAT.

- **Modelo 303 (IVA)** — por **trimestre**: `IVA repercutido` (el devengado en el trimestre)
  menos `IVA soportado` (cuota de los gastos) menos las **compensaciones del REAGP** pagadas a los
  agricultores (**casilla 42**, «Compensaciones régimen especial A.G. y P.»), que salen aparte con la base
  de esas compras y no en el IVA deducible. El **resultado** positivo es *a ingresar*, negativo *a compensar/devolver*.
  Las compras en que la empresa **autoliquida** (C4a, `IvaDeCompras`) suman al devengado —intracomunitarias en 10/11, inversión
  del sujeto pasivo en 12/13— y al deducible: las intracomunitarias en 36/37 y la inversión del sujeto pasivo con el interior,
  28/29. El IVA de las [declaraciones de importación](importaciones.md) va en 32/33 y, si se difirió, también en la 77, que se suma al resultado. De una compra deducible en parte se declara la base en la misma proporción. Lo exento, lo no sujeto y los suplidos no
  suman base. `TotalDevengado` y `TotalADeducir` son los totales de cada lado. El 390 sigue el mismo criterio.
- **Modelo 130 (IRPF)** — **acumulado** desde el 1 de enero: sobre el rendimiento neto acumulado
  (`ingresos − gastos`, en base imponible) se aplica el **20 %**, del que se descuentan las
  **retenciones soportadas** (el IRPF que los clientes retuvieron en tus facturas) y los **pagos
  fraccionados de los trimestres anteriores**. Nunca resulta negativo (mínimo 0).

Las facturas **anuladas** no cuentan. Una **rectificada** sigue contando en su trimestre, que es donde se declaró, y su rectificativa pone o quita
solo la **diferencia** en el suyo (`EfectoDeFacturas`). El 303 y el 390 dicen cuánto de lo devengado es de rectificativas (casillas 14 y 15, y 29 y 30), y lo que las del proveedor cambian de lo deducido va aparte (40 y 41, y 639 y 62). De los gastos
solo cuentan los **registrados**: ni los anulados ni los pendientes de aprobación. Requiere el
permiso `informe.leer`.

**Un solo criterio en todos los informes.** Qué venta cuenta, cuánto y en qué fecha lo decide `EfectoDeFacturas`
(Facturación) y qué gasto cuenta, `EstadosGasto.Computa` (Gastos). Lo aplican el 303 y el 130, el 390
y el 347, el 349, el 111, el 115 y el 190, los libros de IVA (repercutido y soportado), el SII de recibidas,
el beneficio, el panel, la cartera (extracto y periodo medio de pago), los informes de compras y el
analítico por centro. Así el libro de IVA cuadra con el 303.

## Declaraciones anuales (390 y 347)

`GET /informes/declaracion-anual?anio=` calcula, para el ejercicio indicado, los dos resúmenes
anuales. Como los trimestrales, es **ayuda informativa** para la gestoría, no un envío a la AEAT.

- **Modelo 390 (resumen anual de IVA)** — es la suma de los cuatro `303` del año: IVA repercutido
  (el devengado en el ejercicio) menos IVA soportado (gastos del ejercicio) menos las compensaciones
  del REAGP: **casilla 60**, compras que originan compensaciones (la base), y **casilla 61**, las
  compensaciones. El ERP no lleva prorrata, así que la 61 es la compensación entera.

Qué compra es una compensación del REAGP lo decide `CompensacionesReagp`: el gasto con **recibo de
compensación** o, si es anterior al recibo, el de un tipo de IVA del catálogo de la empresa de clase
*compensación agraria* (activo o no; puerto `IConsultaUsoIva.CodigosAsync`; sin puerto, `REAGP12` y
`REAGP105`). Lo usan el 303, el 390, el libro de recibidas y el SII. Los CSV del 303 y del 390 llevan las
filas de las casillas 42, 60 y 61 y el total a deducir. En la interfaz clásica, los paneles del 303 y del
390 enseñan la fila de las compensaciones cuando las hay, y el indicador «IVA soportado» de Gastos ya no
suma la de los recibos.
- **Modelo 347 (operaciones con terceros)** — relación de **clientes** (clave B) y **proveedores**
  (clave A) con los que las operaciones del año superan el umbral legal de **3.005,06 €** (IVA
  incluido), con su provincia y el desglose por trimestre. No cuentan los documentos con retención
  de IRPF (van al 190 o al 180) ni los documentos con terceros de fuera de España (349,
  exportaciones o importaciones); el resumen dice cuántos se han excluido. Requiere el permiso
  `informe.leer`. Detalle, diseño del fichero y parámetros de presentación en
  [modelo 347](modelo-347.md).

## SII (Suministro Inmediato de Información)

`GET /informes/sii?tipo=Emitidas|Recibidas&ejercicio=&periodo=1..12` genera el **XML del libro
registro** de facturas expedidas (`Emitidas`) o recibidas (`Recibidas`) de un mes, con la estructura
y espacios de nombres del SII de la AEAT (`SuministroInformacion.xsd` / `SuministroLR.xsd`,
`IDVersionSii` 1.1, comunicación `A0` de alta). Pensado para grandes empresas obligadas al SII
(&gt;6 M€ de facturación) que deben remitir sus libros en un plazo de 4 días.

Es una generación **mejor esfuerzo, a validar** con el esquema oficial: reutiliza los datos de las
facturas/gastos y el NIF de la empresa (titular). El **envío en vivo** (SOAP + certificado
electrónico) es el paso posterior —igual que en VeriFactu— y solo requiere conectar el certificado
sin rehacer esta generación. Descarga el fichero `application/xml`; requiere el permiso
`datos.exportar`.

### Libro de facturas expedidas

El periodo es el mes en que se devenga el IVA. Si la operación fue otro día que la factura, el registro lleva `FechaOperacion`. Las
facturas anuladas no se envían. `ImporteTotal` es la base con sus impuestos, sin restar la retención de IRPF.

### Libro de facturas recibidas

Cada registro identifica la **factura del proveedor**, no el gasto:

- `IDEmisorFactura` y `Contraparte`: el NIF guardado en el gasto (`ProveedorNif`). Un NIF español
  (también con el prefijo `ES`) va en `NIF`; si empieza por el código de otro país va en `IDOtro`
  (`CodigoPais`, `IDType` 02 = NIF-IVA de la Unión o 04 = documento de su país, `ID`). En las expedidas, igual
  con el cliente (V2d4): cuenta también el país de su domicilio.
- `NumSerieFacturaEmisor`: el nº con que la expidió el proveedor (`NumeroFacturaProveedor`) y
  `FechaExpedicionFacturaEmisor`, la fecha del gasto.
- Los gastos con el mismo NIF, nº y fecha son **una factura** (`FacturasRecibidas.Agrupar`): un
  `DetalleIVA` por tipo, `ImporteTotal` = Σ(base + cuota) y `CuotaDeducible` = Σ cuotas.
- `ClaveRegimenEspecialOTrascendencia` sale de la ficha del proveedor (T5a): `07` si está en el
  criterio de caja, `09` si es una adquisición intracomunitaria, `02` si es un agricultor del REAGP y
  `01` en otro caso o sin ficha.
- **Compras al agricultor del REAGP (T7d3b).** Una factura cuyos gastos son todos compensaciones va con
  `TipoFactura` **F6** (justificantes contables) y clave **02**, aunque la ficha diga otra cosa. Cada
  `DetalleIVA` lleva `BaseImponible`, `PorcentCompensacionREAGYP` e `ImporteCompensacionREAGYP`, sin
  `TipoImpositivo` ni `CuotaSoportada`, y `CuotaDeducible` es la compensación. Si es un **recibo de
  compensación** expedido por la empresa, `IDEmisorFactura` es el NIF de la empresa y el agricultor va en
  `Contraparte`; si es una compra anterior al recibo, el emisor es el agricultor.
  > A confirmar con la validación de la AEAT: quién figura como emisor del recibo. La empresa lo expide
  > (LIVA art. 130), pero hay quien lo declara con el agricultor como emisor. Está en un solo sitio
  > (`GenerarSii`, `FacturaRecibidaSii.ExpedidaPorElTitular`).
- Solo cuentan los gastos registrados. Si alguno del mes no tiene nº o NIF, **no se genera nada**:
  400 `sii.recibidas_incompletas` con los gastos a completar («dd/MM/aaaa proveedor · concepto (sin
  nº / sin NIF / sin nº ni NIF)», hasta 10 y el resto contado). Antes se inventaba el nº
  (`G{año}-{n}`) y el NIF iba vacío, y la AEAT lo habría rechazado.

El **libro de IVA soportado** usa los mismos datos: `Documento` es el nº de la factura del proveedor
o el del recibo o la autofactura (o el concepto si el gasto no tiene ninguno) y `Nif`, el NIF guardado en
el gasto. Lleva **una fila por impuesto** de cada factura, con su nº de registro, las fechas de registro, expedición y
operación, la cuota soportada, la deducible y el recargo de equivalencia (C4a).

En el SII, la clave es la fecha de **expedición** y `FechaRegContable` la de registro; la inversión del sujeto pasivo va en su
bloque y la clave de régimen 09 solo en lo intracomunitario: a un proveedor de la UE que cobra IVA español le toca la 01, y esa
compra tampoco entra en el 349. El 347 deja fuera los suplidos, lo intracomunitario y las importaciones. En los informes de
beneficio y en el 130 el gasto es la base más el IVA no deducible.

## Beneficio (margen bruto y neto)

`GET /informes/beneficio?desde=&hasta=` calcula el beneficio del periodo a partir del **margen por
línea** de las facturas emitidas (venta − coste congelado) y de los gastos:

- **Margen bruto** = `Σ ingresos de venta − Σ coste (precio de compra)`.
- **Beneficio neto** = `margen bruto − gastos genéricos del periodo`.
- **Desglose por artículo/concepto**: unidades, ingresos, coste y margen, ordenado por margen.

El coste sale del **precio de compra congelado** en cada línea al emitir (Catálogo → Facturación),
de modo que el margen no cambia aunque después varíe el coste del producto. Requiere `informe.leer`.

A partir de ese desglose por artículo, la interfaz muestra un **ranking de artículos**: los **más
rentables** (mayor margen), el **rey de las ventas** (mayores ingresos) y **dónde se gana menos**
(menor margen), con el margen en % sobre ingresos. Es una vista derivada, sin endpoint propio.

## Informes de gestión (análisis de negocio)

Además de los informes fiscales, hay un bloque de **análisis de gestión** (pantalla *Análisis de
gestión*) que agrega los datos que ya exponen los demás módulos, sin persistencia propia:

- **Ventas por cliente** (`GET /informes/ventas-cliente?desde=&hasta=`): ranking de clientes por total
  facturado del periodo (nº de facturas, base y total). Excluye facturas anuladas y rectificadas.
- **Ventas por artículo** (`GET /informes/ventas-articulo?desde=&hasta=`): unidades, ingresos, coste y
  **margen** por artículo (a partir del margen por línea de las facturas), ordenado por ingresos.
- **Rentabilidad por cliente** (`GET /informes/margen-cliente?desde=&hasta=`): ingresos, coste y
  **margen** (importe y % sobre ingresos) agregados por cliente, **ordenado por margen**. Complementa al
  ranking por facturación mostrando *quién deja más beneficio*, no solo quién factura más. El margen sale
  del coste guardado en cada línea de factura (snapshot), igual que el informe de beneficio.
- **Rentabilidad por comercial** (`GET /informes/margen-comercial?desde=&hasta=`): el mismo margen
  agregado por el **comercial/agente** congelado en cada factura (las ventas sin comercial van a su
  propio grupo). Complementa al informe de comisiones (que mide base facturada) mostrando qué comercial
  aporta más margen, no solo más volumen.
- **Compras por proveedor** (`GET /informes/compras-proveedor?desde=&hasta=`): gasto agregado por
  proveedor del periodo (resuelve el nombre por el maestro de proveedores o el texto libre del gasto).
- **Comparativa mensual** (`GET /informes/comparativa-mensual?anio=`): ventas, gastos y resultado mes a
  mes del ejercicio (bases imponibles), para ver evolución y estacionalidad.
- **Rotación de existencias** (`GET /informes/rotacion-stock?desde=&hasta=`): cuántas **veces al año** se renueva cada artículo, sobre las
  existencias que ha habido de media, y los **días de cobertura** al ritmo al que sale. Es el mismo cálculo que
  [Almacén → Rotación](inventario.md#informes-de-almacén-al6b), que además filtra por almacén y familia y dice lo que lleva parado. Antes de AL6b
  dividía lo vendido entre lo que hay hoy, y podía salir vacío.
- **Extracto de tercero** (`GET /informes/extracto-tercero?tipo=Cliente|Proveedor&terceroId=&desde=&hasta=`):
  documentos de un cliente (facturas/cobros) o proveedor (gastos/pagos) con total, liquidado y
  pendiente.
- **Aging de cartera** (`GET /informes/aging-cartera`): antigüedad del saldo **pendiente de cobro** a
  día de hoy, clasificado por tramos de vencimiento (por vencer, 1-30, 31-60, 61-90, más de 90 días). Lo que los
  clientes tienen a favor va en su fila, en negativo.
- **Periodo medio de cobro y pago** (`GET /informes/periodo-medio?desde=&hasta=`): el **DSO** (periodo
  medio de cobro) y el **DPO** (periodo medio de pago) del periodo, en días, con la fórmula clásica
  `saldo pendiente ÷ flujo × días del periodo` (DSO sobre ventas/cobros, DPO sobre compras/pagos), y el
  **ciclo de caja** = DSO − DPO. Un ciclo positivo indica que la empresa financia a sus clientes más
  días de los que le financian sus proveedores (más necesidad de circulante). Devuelve también los
  componentes (ventas, pendiente de cobro, compras, pendiente de pago). Excluye facturas anuladas o
  rectificadas y gastos anulados.

- **Comparativa interanual (YoY)** (`GET /informes/comparativa-interanual?anio=`): ventas (base
  imponible de facturas que cuentan) de cada mes del ejercicio frente al **mismo mes del ejercicio
  anterior**, con la variación absoluta y el **porcentaje de crecimiento** (año contra año), más los
  totales. El porcentaje es `null` cuando el mes anterior no tuvo ventas (no hay base).
- **Análisis ABC (Pareto)** (`GET /informes/abc?dimension=clientes|articulos&desde=&hasta=`): clasifica
  los **clientes** (por total facturado) o los **artículos** (por ingresos) del periodo según su
  contribución **acumulada**: clase **A** hasta el 80 %, **B** hasta el 95 % y **C** el resto (el
  elemento que cruza un umbral se queda en la clase inferior, de modo que el que alcanza el 80 % sigue
  siendo A). Devuelve, por elemento, su importe, peso individual y acumulado y su clase, y un resumen por
  clase (nº, importe y %). Se compone sobre los informes de ventas por cliente/artículo.

Los informes de cartera (extracto, aging y periodo medio) cruzan los documentos con lo liquidado en Tesorería mediante una consulta agregada
(`IConsultaTesoreria.LiquidadoPorDocumentosAsync`, un solo `GROUP BY`) para calcular el pendiente sin
una consulta por documento. Todos requieren el permiso `informe.leer`.

### Cuadro de mando comercial

`GET /informes/cuadro-mando-comercial?desde=&hasta=` consolida la visión comercial del periodo:

- **KPIs**: facturado (base imponible), margen bruto y % de margen, nº de facturas, **ticket medio**
  (facturado ÷ nº facturas) y nº de clientes activos.
- **Embudo** presupuesto → pedido → albarán → factura: recuento e importe (base) de cada etapa y la
  **tasa de conversión** respecto a la etapa anterior. Las etapas previas (presupuestos, pedidos no
  cancelados, albaranes) las aporta Facturación por el puerto `IConsultaEmbudoVentas`; la etapa de
  facturas se deduce de las ventas reales del periodo (misma regla que el resto: excluye anuladas y
  rectificadas), para no duplicar el criterio de «qué cuenta como venta».
- **Rankings**: top 5 de clientes (por base) y de artículos (por margen).

Se compone reutilizando los informes existentes (ventas por cliente/artículo, beneficio) más el puerto
del embudo; sin persistencia propia. En la pantalla *Análisis de gestión* se muestra como primer panel.

## Cierre de caja (arqueo diario)

`GET /informes/cierre-caja?dia=` devuelve el **cierre de caja** de un día a partir de los movimientos
de Tesorería: **total cobrado** desglosado por **método de pago** (efectivo, tarjeta, Bizum…), total
pagado (salidas) y **neto**. Pensado para cuadrar la caja de una tienda al cerrar; accesible desde el
botón *Cierre de caja* del TPV.

## Actividad de clientes y proveedores

`ConsultarActividadTerceros` (`AlxorCore.Informes/Aplicacion/ActividadTerceros.cs`) da las ventas de cada
cliente y las compras de cada proveedor del ejercicio, para la columna «Ventas/Compras {año}» de las listas
y la vista rápida.

- **Periodo**: el ejercicio pedido (`?ejercicio=`, 2000–2100; por defecto el actual) hasta hoy, o hasta el
  31/12 si ya pasó. Se compara con el ejercicio anterior **hasta el mismo día** (el 29/02 pasa al 28/02) y
  con el anterior completo.
- **Qué cuenta**: facturas emitidas que computan (`EstadosVentaFactura.Cuenta`: sin anuladas ni
  rectificadas) y gastos registrados (`EstadosGasto.Computa`); la cifra es la **base imponible**, con el
  total con impuestos al lado.
- **Lista**: solo los terceros con movimiento en el ejercicio o en el anterior, de más a menos.
- **Un tercero**: además, la **variación** frente al mismo periodo del año anterior (en %, con un decimal;
  sin cifra si entonces no hubo), lo **pendiente** de cobro o pago de todas sus facturas de cualquier
  ejercicio (total menos lo liquidado en tesorería) con cuántas lo están, y las **5 últimas facturas** en
  cualquier estado (las anuladas, con pendiente 0).

## Ficha de situación de clientes y proveedores (T7e2a)

`ConsultarSituacionTerceros` (`AlxorCore.Informes/Aplicacion/SituacionTerceros.cs`) junta en una consulta lo
abierto con un tercero en la empresa activa: riesgo (`CalculoRiesgoClientes`), albaranes sin facturar
(`CalculoPendienteFacturar.AlbaranesAsync`), presupuestos en borrador, actividad del ejercicio, bloqueos
vigentes de su ámbito y, del lado de compras, la cartera de pagos (`GenerarCarteraPagos`) y los pedidos y
albaranes abiertos (`ConsultarPendienteCompras`, en Compras). `ImpresoSituacionTerceros` lo convierte en el
impreso. El detalle funcional está en `terceros.md`.

## Informe de riesgo de clientes (T7e2b)

`ConsultarInformeRiesgoClientes` reúne el riesgo de cada cliente con su comercial, zona, tipo y bloqueo de ventas,
lo filtra (comercial, zona, tipo, estado, con vencido, con límite, con bloqueo, riesgo y días mínimos, bajas), lo
ordena y lo agrupa con subtotales. `ImpresoInformeRiesgo` lo imprime (sobre `GenerarPdfInforme`, con anchos de
columna propios) y lo exporta a CSV. El detalle funcional está en `riesgo.md`.

## Listado y detalle de terceros (T7e3a)

`ConsultarListadoTerceros` reúne clientes o proveedores (con los acreedores) de la empresa activa con su contacto
(`IConsultaContactabilidad.DeSujetosAsync`, en una consulta para todos los sujetos), comercial, zona, forma de pago
de las condiciones y bloqueo vigente; los filtra, ordena y agrupa. Para el detalle añade, de cada uno, la ficha
completa, tarifa, transportista, IBAN de la empresa y días de pago de sus condiciones y bloqueos.
`ImpresoListadoTerceros` imprime el listado (`GenerarPdfInforme`), compone el libro de fichas del detalle
(`GenerarPdfFicha.LibroAsync`) y exporta el CSV. El detalle funcional está en `terceros.md`.

## Etiquetas y mailing de terceros (T7e3b)

Sobre el mismo listado, `ConsultarListadoTerceros.EtiquetasAsync` compone las etiquetas de correspondencia
(dirección fiscal o de envío, «A/A», copias, posición de inicio) y `MailingAsync` los destinatarios de un mailing
con el consentimiento de comunicaciones comerciales del sujeto. `ImpresoCorrespondenciaTerceros` las pasa a hojas
A4 de etiquetas (`GenerarPdfEtiquetas`) y exporta el CSV del mailing. El detalle funcional está en `terceros.md`.

## Precios de compra (A5c)

`ConsultarPreciosCompra` da lo que cuesta cada artículo en cada proveedor un día (hoy, si no se dice otro) con las
[condiciones del proveedor](catalogo.md#multiproveedor): tramos por cantidad, descuentos y neto en su divisa, y lo que sale en euros
la unidad base, que es lo que permite comparar. De cada precio dice cuánto ha cambiado respecto al anterior, si otro proveedor lo da
más barato y cuánto, desde y hasta cuándo vale, el siguiente que ya está puesto y la última compra. Solo se compara con
proveedores a los que se puede comprar, y se compara con todos aunque se filtre uno.

Filtra por proveedor, familia (con sus subfamilias), texto, proveedor habitual y situación: han subido, han bajado, hay otro más
barato, terminan en 30 días, llevan más de un año sin cambiar, tienen otro ya puesto o no tienen precio. Agrupa por proveedor,
artículo o familia. `ImpresoPreciosCompra` lo imprime y lo exporta a CSV, un tramo por fila y con las columnas que lee la
importación de tarifas: se le puede mandar al proveedor, que cambie los precios y volver a importarlo.

En pantalla es **Compras → Precios de compra** (también desde la ficha del proveedor). Desde ahí se
[modifican en bloque y se importa la tarifa](catalogo.md#cambiar-muchos-precios-de-compra-a-la-vez-a5c).

## Precios de venta (A6c2)

`ConsultarPreciosVenta` da la lista de precios de una tarifa, de un cliente o de un tipo de cliente un día, con el mismo `LibroPrecios` que
pone el precio en los documentos: lo que sale en la lista es lo que se cobra. Cada precio va en la unidad, la divisa y el IVA en los que
está puesto. Lo que la tarifa no tiene sale al precio de la ficha, pasado a la divisa de la lista con el cambio de ese día; si falta el
cambio, lo dice en vez de inventarlo. Con otro día para comparar, cuánto sube o baja cada uno.

`ImpresoPreciosVenta` lo imprime en vertical, sin decir de dónde sale cada precio porque es para el cliente, y lo exporta a CSV con las
columnas que lee la importación. Lo que se ve en pantalla está en [tarifas](tarifas.md#la-lista-de-precios).

## Cambios de precio (A6c2)

`ConsultarCambiosPrecio` lee `CambiosDePrecio` (Catálogo), que junta el histórico de las tarifas y los precios especiales (`cambio_precio_venta`)
con el de las fichas (`historico_precio`), del que solo salen los cambios del precio de venta. Pone el nombre de cada tarifa, cliente y tipo, y
quita los clientes y los artículos que el usuario no puede ver; sin `cliente.leer` no salen los precios especiales. El resumen cuenta todos los
que cumplen los filtros aunque se devuelva solo una parte. Hasta 10.000 cambios: con más, pide acortar las fechas.

`ImpresoCambiosPrecio` lo imprime en apaisado y lo exporta a CSV con lo de antes y lo de ahora en columnas separadas. Lo que se ve en pantalla
está en [tarifas](tarifas.md#los-cambios-de-precio). En todos los informes impresos, una fila de varias líneas ya no se parte entre dos páginas.

## Márgenes (A8a)

`ConsultarMargenes` mide lo que deja cada artículo que se vende, por unidad base y en euros: su precio sin IVA (el de la ficha o el de una
tarifa hoy, con sus descuentos y pasado a euros) menos su coste (el precio de compra de la ficha, el coste medio del almacén o el de la última
entrada). Si se pide uno del almacén y no ha entrado nunca, usa el de la ficha y lo dice. Las plantillas no salen: salen sus variantes.

Cada artículo está en una sola situación: sin precio, sin coste, por debajo del coste, por debajo del margen que se quiere en su familia, en
su objetivo o sin objetivo. El resumen cuenta cada una entre los que cumplen los demás filtros. Se agrupa por familia o marca y se ordena por
nombre, por código o por los que menos dejan; se imprime en apaisado y se exporta a CSV. Con los precios de la ficha, los que no llegan se
marcan y se [cambian en bloque](catalogo.md#cambiar-los-precios-de-muchas-fichas-a-la-vez-a8a).

Para que una empresa del grupo venda a otro precio no hace falta otra ficha: su [tarifa](tarifas.md) con ámbito de empresa, elegida en
«Precio de venta».

## Análisis de datos (V5b)

**Ventas › Análisis › Análisis de ventas** (`/analisis-ventas`) es un informe que se compone: se eligen los datos, las
dimensiones de las filas (hasta 4, una dentro de otra), las medidas (hasta 12), una dimensión en columnas, el periodo, con
qué se compara, los filtros, el orden y el límite. La misma pantalla sirve para otras áreas: cada módulo aporta sus datos y
aparecen solos. **Compras › Análisis › Análisis de compras** (`/analisis-compras`) es la de [compras](compras.md#informes-de-compras-c8).

- **Datos de ventas** (`DatosDeVentas`): facturación (facturas, rectificativas y tickets), albaranes, pedidos, presupuestos
  y devoluciones, línea a línea. Las dimensiones salen de los maestros (cliente, tipo, comercial, zona, provincia, país,
  mercado, artículo, familia, marca, almacén, centro de coste…), de las fechas (año, trimestre, mes, semana, día) y del
  documento (serie, procedencia, pedido, albarán, causa…). Las medidas, de importes, resultado, unidades y recuentos.
- **35 informes predefinidos** (`InformesPredefinidos`): ventas por cliente, artículo, familia, comercial, zona o mercado;
  evolución mensual; cruces por mes; variación sobre el año anterior; ABC; márgenes; descuentos; conceptos adicionales;
  entregas; cartera y nivel de servicio; conversión de presupuestos; devoluciones. Cada usuario guarda los suyos con las
  vistas de informe de siempre y, con `empresa.ajustes`, los comparte.
- **De un total a sus documentos**: el menú de cada fila filtra por ella, la abre por otra dimensión o enseña sus
  registros, con enlace al documento. Los registros respetan los filtros y las condiciones del informe.
- **Salidas**: PDF (hasta 16 columnas de cifras), Excel con números y fechas de verdad, y CSV. El PDF lleva los grupos con
  su subtotal; la hoja de cálculo, una fila por combinación con cada código en su columna.

Criterios:

- **Qué es una venta**: el mismo criterio de los demás informes (`FacturaResumen.CuentaEnTotales`). Un ticket canjeado se
  cuenta una vez y es de quien tiene la factura; una rectificativa por concurso o impago no baja las ventas; al sustituir
  una factura, la original se resta a su propio cliente. Los suplidos no son ventas.
- **Importes en euros**, al cambio del documento. Los conceptos adicionales van con su artículo y no suman unidades.
- **Comparación** con el mismo periodo del año anterior o con el periodo anterior. Un periodo que empieza el día 1 se compara
  con los meses naturales anteriores y, si el último está en curso, hasta el mismo día: del 1 de octubre al 24 de diciembre,
  con del 1 de julio al 24 de septiembre. La variación de un importe negativo se calcula sobre su valor absoluto.
- **Nivel de servicio**, servido en plazo y plazo medio se ponderan por el importe de cada línea, porque kilos, horas y
  unidades no se pueden sumar. Lo que no tiene precio se pondera por su cantidad.
- **ABC**: A hasta el 80 % acumulado, B hasta el 95 % y C el resto.

Piezas: `MotorAnalisis` valida la consulta y arma el resultado, `ConstructorSql` escribe una sola sentencia con
`GROUPING SETS` (nunca con texto del usuario: solo claves del catálogo y parámetros), `EjecutorAnalisis` la ejecuta con el rol
restringido y el aislamiento por empresa de la base de datos, en una transacción de solo lectura, e `ImpresoAnalisis` prepara
las salidas.

Los seis informes de ventas del catálogo anterior (ventas por cliente y por artículo, rentabilidad por cliente y por comercial, ABC y
comparativa interanual) abren ahora esta pantalla; sus rutas de la API se mantienen.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/informes/dashboard` | permiso `informe.leer` | Panel principal. |
| `GET` | `/informes/analisis/catalogo?area=ventas` | `informe.leer` | Datos con sus fechas, dimensiones y medidas, e informes predefinidos. |
| `POST` | `/informes/analisis/consulta` | `informe.leer` | El resultado de un informe: total, grupos y subtotales, comparación, columnas, participación y ABC. |
| `POST` | `/informes/analisis/registros` | `informe.leer` | Los documentos que hay detrás: los 500 más recientes y sus totales. |
| `GET` | `/informes/analisis/{datos}/valores?dimension=&texto=&fecha=&desde=&hasta=` | `informe.leer` | Valores de una dimensión para filtrar (hasta 200). |
| `POST` | `/informes/analisis/pdf` · `/excel` · `/csv` · `/registros/excel` | `informe.leer` (PDF) · `datos.exportar` | El informe o sus registros en un fichero. |
| `GET` | `/informes/documentos-pendientes/{presupuestos\|pedidos\|albaranes}` · `/pdf` · `/csv` | `informe.leer` · `datos.exportar` (CSV) | Documentos de venta pendientes. Filtros: `desde`, `hasta`, `cliente`, `comercial`, `zona`, `almacen`, `texto`, `situacion`, `agrupar`; `resumen=true` en el PDF. Ver [ventas](ventas.md). |
| `GET` | `/informes/compras-pendientes/{pedidos\|albaranes\|devoluciones}` · `/pdf` · `/csv` | `informe.leer` · `datos.exportar` (CSV) | Documentos de compra pendientes. Filtros: `desde`, `hasta`, `proveedor`, `comprador`, `almacen`, `texto`, `situacion`, `agrupar`; `resumen` en el PDF. |
| `GET` | `/informes/compras-pendientes/cotejo` | `informe.leer` | Saldo de la 4009 frente a los albaranes por facturar. Vacío si la empresa no los contabiliza. |
| `GET` | `/informes/libro-iva` | permiso `informe.leer` | Libro de IVA del periodo. |
| `GET` | `/informes/libro-iva/csv` | permiso `datos.exportar` | Exportación CSV. |
| `GET` | `/informes/igic/csv` | permiso `datos.exportar` | Liquidación del IGIC de un trimestre (420) o del año (425). |
| `GET` | `/informes/resumen-trimestral` | permiso `informe.leer` | Resúmenes 303 (IVA) y 130 (IRPF) del trimestre. |
| `GET` | `/informes/declaracion-anual` | permiso `informe.leer` | Declaraciones anuales 390 (IVA) y 347 (terceros). |
| `GET` | `/informes/sii` | permiso `datos.exportar` | XML del SII (libro de facturas emitidas o recibidas de un mes). |
| `GET` | `/informes/modelo-111` · `/modelo-115` | permiso `informe.leer` | Retenciones del trimestre: profesionales y agrarias (111) y alquileres (115). Ver [modelos de retenciones](modelos-retenciones-irpf.md). |
| `GET` | `/informes/modelo-190` · `/modelo-190/fichero` | `informe.leer` · `datos.exportar` | Resumen anual de retenciones y fichero de la AEAT (`justificante`, `sustituye` y `contacto` opcionales). |
| `GET` | `/informes/modelo-347/fichero` | `datos.exportar` | Fichero AEAT del 347 (`justificante`, `sustituye` y `contacto` opcionales). Ver [modelo 347](modelo-347.md). |
| `GET` | `/informes/modelo-349` · `/modelo-349/fichero` | `informe.leer` · `datos.exportar` | 349 del trimestre (operadores y rectificaciones) y su fichero AEAT. Ver [modelo 349](modelo-349.md). |
| `GET` | `/informes/ventas-cliente` | permiso `informe.leer` | Ventas por cliente del periodo. |
| `GET` | `/informes/ventas-articulo` | permiso `informe.leer` | Ventas por artículo (con margen). |
| `GET` | `/informes/margen-cliente` | permiso `informe.leer` | Rentabilidad por cliente (ingresos, coste, margen y %). |
| `GET` | `/informes/margen-comercial` | permiso `informe.leer` | Rentabilidad por comercial (ingresos, coste, margen y %). |
| `GET` | `/informes/cuadro-mando-comercial` | permiso `informe.leer` | KPIs, embudo comercial y rankings. |
| `GET` | `/informes/compras-proveedor` | permiso `informe.leer` | Compras/gastos por proveedor. |
| `GET` | `/informes/comparativa-mensual` | permiso `informe.leer` | Ventas/gastos/resultado mes a mes. |
| `GET` | `/informes/rotacion-stock` | permiso `informe.leer` | Rotación y cobertura de existencias. |
| `GET` | `/informes/extracto-tercero` | permiso `informe.leer` | Extracto de cliente o proveedor. |
| `GET` | `/informes/aging-cartera` | permiso `informe.leer` | Antigüedad de la cartera de cobro. |
| `GET` | `/informes/periodo-medio` | permiso `informe.leer` | Periodo medio de cobro (DSO), de pago (DPO) y ciclo de caja. |
| `GET` | `/informes/abc` | permiso `informe.leer` | Análisis ABC (Pareto) de clientes o artículos. |
| `GET` | `/informes/comparativa-interanual` | permiso `informe.leer` | Comparativa interanual (YoY) de ventas. |
| `GET` | `/informes/beneficio` | permiso `informe.leer` | Beneficio del periodo (margen bruto y neto). |
| `GET` | `/informes/cierre-caja?dia=` | permiso `informe.leer` | Cierre de caja de un día (cobrado por método, pagado, neto). |
| `GET` | `/clientes/actividad?ejercicio=` | permiso `factura.leer` | Ventas del ejercicio por cliente frente al anterior. |
| `GET` | `/clientes/{id}/actividad?ejercicio=` | permiso `factura.leer` | Ventas, variación, pendiente de cobro y últimas facturas de un cliente. |
| `GET` | `/proveedores/actividad?ejercicio=` | permiso `gasto.leer` | Compras del ejercicio por proveedor frente al anterior. |
| `GET` | `/proveedores/{id}/actividad?ejercicio=` | permiso `gasto.leer` | Compras, variación, pendiente de pago y últimas facturas recibidas de un proveedor. |
| `GET` | `/clientes/{id}/situacion` · `/situacion/pdf` | permiso `cliente.leer` | Ficha de situación del cliente y su impreso (T7e2a). |
| `GET` | `/proveedores/{id}/situacion` · `/situacion/pdf` | permiso `compra.leer` | Ficha de situación del proveedor o acreedor y su impreso (T7e2a). |
| `GET` | `/informes/riesgo-clientes` · `/riesgo-clientes/pdf` | permiso `informe.leer` | Informe de riesgo de clientes y su impreso (T7e2b). Parámetros: `comercial`, `zona` (id o `sin`), `tipo` (nombre o `sin`), `estados` (lista separada por comas), `soloVencido`, `soloLimite`, `soloBloqueados`, `bajas`, `riesgoMinimo`, `diasMinimo`, `agrupar` (`Ninguna`, `Comercial`, `Zona`, `Tipo`, `Estado`) y `orden` (`Consumo`, `Riesgo`, `Vencido`, `Antiguedad`, `Nombre`, `Codigo`). |
| `GET` | `/informes/riesgo-clientes/csv` | permiso `datos.exportar` | El mismo informe en CSV (T7e2b). |
| `GET` | `/informes/precios-compra` · `/precios-compra/pdf` | `informe.leer`, `producto.leer` y `compra.leer` | Precios de compra y su impreso (A5c). Parámetros: `dia`, `proveedor`, `familia` (id o `sin`), `texto`, `situacion` (`Todas`, `Suben`, `Bajan`, `HayMasBarato`, `Terminan`, `Antiguos`, `SinPrecio`, `ConPrecioFuturo`), `soloHabituales`, `incluirBajas`, `agrupar` (`Proveedor`, `Articulo`, `Familia`, `Ninguna`) y `orden` (`Articulo`, `Codigo`, `Precio`, `Variacion`, `Antiguedad`). |
| `GET` | `/informes/precios-compra/csv` | `datos.exportar`, `producto.leer` y `compra.leer` | Los mismos precios en CSV con BOM, un tramo por fila (A5c). |
| `GET` | `/informes/precios-venta` · `/precios-venta/pdf` | `informe.leer` y `producto.leer`; la de un cliente, también `cliente.leer` | Lista de precios de venta y su impreso (A6c2). Parámetros: `tarifa`, `cliente` o `tipoCliente` (ninguno: la tarifa por defecto), `dia`, `comparar`, `conIva`, `familia` (id o `sin`), `texto`, `situacion` (`Todas`, `Propios`, `DeFicha`, `Ofertas`, `Suben`, `Bajan`, `SinPrecio`), `variantes`, `agrupar` (`Familia`, `Ninguna`) y `orden`. En el PDF, `codigoBarras` y `soloNeto`. |
| `GET` `POST` | `/informes/precios-venta/csv` · `/precios-venta/correo` | `datos.exportar` y lo anterior | La misma lista en CSV, un tramo por fila, y su envío en PDF por correo (A6c2). |
| `GET` `POST` | `/informes/precios-venta/catalogo` · `/catalogo/correo` | los de la lista de precios | **Catálogo con fotos** (A8c): la misma lista, con sus filtros, en un PDF para el cliente, y su envío por correo. Parámetros: `formato` (`DosColumnas`, `TresColumnas`, `Lista`), `titulo`, `portada`, `paginaPorFamilia`, `soloConFoto`, `precios` (en `false`, sin ellos), `codigo`, `codigoBarras`, `conMarca`, `descripcion`, `unidades` y `caracteristicas`. Una variante sin foto lleva la de su plantilla. Hasta 1.500 artículos. |
| `GET` | `/informes/codigos-barras` · `/codigos-barras/pdf` | `producto.leer` | Códigos de barras de los artículos y su impreso (A8c): uno por línea, con su unidad, y los artículos que no tienen. Parámetros: `situacion` (`Todos`, `SinCodigo`, `Cajas`, `CajasSinCodigo`, `Propios`, `Revisar`: los que no cumplen su dígito de control), `familia` (id o `sin`), `marca`, `texto` (también el código) e `inactivos` (también los de baja). Los servicios no cuentan como artículos sin código. |
| `GET` | `/informes/codigos-barras/csv` | `datos.exportar` y lo anterior | Los mismos códigos en CSV con BOM (A8c). |
| `GET` | `/informes/cambios-precio` · `/cambios-precio/pdf` | `informe.leer` y `producto.leer`; los de clientes, también `cliente.leer` | Cambios de precio de venta y su impreso (A6c2). Parámetros: `desde`, `hasta` (sin ellos, los últimos 30 días), `de` (`Ficha`, `Tarifa`, `Cliente`, `TipoCliente`), `id`, `articulo`, `familia` (id o `sin`), `texto`, `usuario`, `proceso` (`Manual`, `Copia`, `Modificacion`, `Importacion`), `situacion` (`Todas`, `Suben`, `Bajan`, `Nuevos`, `Quitados`, `Otros`), `agrupar` (`Dia`, `Origen`, `Articulo`, `Familia`, `Usuario`, `Ninguna`) y `limite` (500; el impreso los lleva todos). |
| `GET` | `/informes/cambios-precio/csv` | `datos.exportar` y lo anterior | Los mismos cambios en CSV con BOM, uno por fila (A6c2). |
| `GET` | `/informes/margenes` · `/margenes/pdf` | `informe.leer` y `producto.leer` | Márgenes y su impreso (A8a). Parámetros: `coste` (`Ficha`, `Medio`, `UltimaCompra`), `tarifa`, `familia` (id o `sin`), `marca`, `texto`, `situacion`, `agrupar` (`Familia`, `Marca`, `Ninguna`) y `orden` (`Articulo`, `Codigo`, `Margen`). |
| `GET` | `/informes/cargos-acreedor` · `/cargos-acreedor/pdf` | `informe.leer` | Lo que se debe a cada acreedor por los cargos de las ventas y su impreso (V4c2; ver [conceptos adicionales](conceptos-adicionales.md#cargos-por-acreedor)). Parámetros: `desde`, `hasta`, `acreedor`, `situacion` (`Todo`, `Facturado`, `SinFacturar`). |
| `GET` | `/informes/cargos-acreedor/csv` | `datos.exportar` | Lo mismo en CSV con BOM, un cargo por fila (V4c2). |
| `GET` | `/informes/margenes/csv` | `datos.exportar` y lo anterior | Los mismos márgenes en CSV con BOM, un artículo por fila (A8a). |
| `GET` | `/informes/terceros` · `/terceros/pdf` | `informe.leer` y `cliente.leer` (clientes) o `compra.leer` (proveedores y acreedores) | Listado de terceros y su impreso (T7e3a). Parámetros: `clase` (`Clientes`, `Proveedores`, `Acreedores`, `ProveedoresYAcreedores`), `texto`, `comercial` y `zona` (id o `sin`), `tipo` (nombre o `sin`), `provincia`, `pais`, `cpDesde`, `cpHasta`, `altaDesde`, `altaHasta`, `estado` (`Alta`, `Baja`, `Todos`), `potenciales` (`Incluir`, `Solo`, `Excluir`), `tipoAcreedor`, `soloBloqueados`, `conEmail`, `agrupar` (`Ninguna`, `Comercial`, `Zona`, `Tipo`, `Provincia`, `Pais`) y `orden` (`Nombre`, `Codigo`, `CodigoPostal`, `Poblacion`). |
| `GET` | `/informes/terceros/detalle/pdf` | los mismos | Detalle de datos: la ficha completa de cada tercero del listado (`unaPorPagina=true` para una por hoja; hasta 2.000). |
| `GET` | `/informes/terceros/csv` | `datos.exportar` y el de ver esos terceros | El listado en CSV con BOM. Filtro `comunicaciones` (`Acepta`, `SinIndicar`, `Rechaza`, `NoRechaza`) en todas las rutas del listado (T7e3b). |
| `GET` | `/informes/terceros/etiquetas/formatos` | `informe.leer` | Hojas A4 de etiquetas adhesivas con su medida, columnas, filas y márgenes. |
| `GET` | `/informes/terceros/etiquetas` · `/etiquetas/pdf` | los del listado | Etiquetas de correspondencia de los terceros del listado (T7e3b): `formato`, `direccion` (`fiscal`, `envio`), `conContacto`, `nombreComercial`, `posicion`, `copias`. |
| `GET` | `/informes/terceros/mailing` | los del listado | Destinatarios del mailing: los que aceptan comunicaciones comerciales, con email y sin repetir, y cuántos quedan fuera y por qué; `incluirSinIndicar=true` añade los clientes sin indicar (art. 21.2 LSSI). |
| `GET` | `/informes/terceros/mailing/csv` | `datos.exportar` y el de ver esos terceros | Los destinatarios en CSV con BOM. |

## Tests

- **Unitarios**: exportador CSV (cabecera, asientos, totales, escapado); resúmenes fiscales (303
  repercutido − soportado por trimestre; 130 acumulado con el 20 %, retenciones, pagos anteriores y
  suelo en 0; exclusión de facturas anuladas/rectificadas; trimestre fuera de rango).
- **Integración**: dashboard (facturado/gastado/pendientes y su actualización tras un cobro), libro
  de IVA repercutido, exportación CSV y resumen trimestral (303 y 130); generación del XML del SII
  (facturas emitidas y recibidas del periodo, periodo fuera de rango); informes de gestión (ventas por
  cliente ordenadas, ventas por artículo con margen, compras por proveedor, comparativa mensual,
  rotación de stock, y aging + extracto con actualización del pendiente tras un cobro parcial).
- **IVA por fecha de entrega (V1b2)**: unitarios `DevengoIvaTests` (Facturación), `ResumenesFiscalesTests`, `Modelo347CalculoTests`, `Modelo349Tests` y
  `LibroIvaCsvTests`; integración `IvaPorFechaDeEntregaTests` (303, 130, libro, SII, VeriFactu, Facturae, 349, rectificativa y aviso fuera de
  plazo); React `informes.test.tsx` y `Facturas.test.tsx`.
- **Compensaciones del REAGP (T7d3b)**: unitarios `CompensacionesReagpTests` (9: qué gasto es una
  compensación, códigos del catálogo y desactivados, 303 con la casilla 42 y su CSV, libro y CSV de
  recibidas, SII F6/02 del recibo con la empresa como emisor, compra antigua sin recibo con el agricultor
  como emisor, factura al 21 % que sigue F1) y `Modelo347CalculoTests` (390 con las casillas 60 y 61);
  integración `ReagpFiscalEndpointsTests` (5: 303 y 390 con sus CSV, libro de recibidas, SII, 111 y 190
  con la subclave H01 y catálogo de claves); React `informes.test.tsx` (+4).
- **Precios de compra (A5c)**: unitarios `ImpresoPreciosCompraTests` y, en Catálogo, `ListasDePreciosProveedorTests`; integración
  `PreciosCompraEndpointsTests` (comparación entre proveedores, cambio en bloque con redondeo y oferta en curso, tarifa en Excel y
  en CSV, columnas indicadas a mano y exportar para volver a importar); React `precios-compra.test.tsx`.
- **Precios de venta (A6c2)**: unitarios `ImpresoPreciosVentaTests` y, en Catálogo, `LibroPreciosTests`; integración
  `PreciosVentaEndpointsTests` (tarifa, cliente y tipo, comparación con otro día, variantes, divisa sin cambio, otra empresa, PDF,
  correo y CSV que se vuelve a importar); React `precios-venta.test.tsx`.
- **Cambios de precio (A6c2)**: unitarios `ImpresoCambiosPrecioTests` (impreso, CSV y el día de la península en los cambios de hora) y, en Catálogo,
  `LineaPrecioVentaTests` (a cuál sustituye y variación a igual cantidad); integración `CambiosPrecioEndpointsTests` (tarifas, clientes y
  fichas juntos, filtros, agrupaciones, calculados y quitados, PDF, CSV y otra empresa) e `InformePdfEndpointsTests` (filas enteras en cada
  página); React `cambios-precio.test.tsx`.
- **Análisis de datos (V5b)**: unitarios `AnalisisTests` (validación, periodos que se comparan, subtotales, columnas, límites, participación, ABC,
  impreso, hoja de cálculo y CSV); integración `AnalisisVentasEndpointsTests` (iguales a los informes de siempre, tickets canjeados, divisa,
  conceptos, medidas de cada clase de documento, todas las dimensiones y medidas en filas, columnas y filtros, registros, permisos y otra
  empresa); React `analisis.test.ts` y `analisis-ventas.test.tsx`.
- **Actividad de terceros** (`ActividadTercerosTests`, `ActividadTercerosEndpointsTests`): ejercicio frente
  al anterior hasta el mismo día y completo, ejercicio pasado, 29 de febrero, pendiente de cualquier
  ejercicio, orden de las últimas facturas, anuladas sin pendiente, compras desde gastos y ejercicio fuera
  de rango (400).
