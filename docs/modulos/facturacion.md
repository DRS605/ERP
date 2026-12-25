# Módulo Facturación

El corazón fiscal de ALXOR Core: **emisión de facturas**. Compone clientes (Terceros),
productos/impuestos (Catálogo) y la numeración correlativa (Organización).

## Flujo estrella

`POST /facturas` con el cliente y las líneas emite la factura en un paso: calcula IVA por línea y la
retención de IRPF, congela los datos del cliente y de las líneas, y asigna el número correlativo.

Cada línea puede indicar un `ProductoId` (toma nombre, precio e IVA por defecto del producto) o
escribirse a mano (`Descripcion`, `PrecioUnitario`, `CodigoIva`). El IRPF por defecto se toma del
cliente si no se indica.

**Vencimiento**: la factura guarda su `fecha_vencimiento` (plazo de pago). El comando admite
`DiasVencimiento` (0 = contado, 30, 60…) y se calcula sobre la fecha de emisión. La **cartera de
cobro** de la interfaz cruza el vencimiento con el saldo de Tesorería para marcar las facturas
**vencidas** y totalizar el importe vencido.

## Cálculo de importes

- Por línea: `base = redondeo(cantidad × precio × (1 − descuento%))`, `cuota = redondeo(base × IVA%)`.
- Totales: `base_imponible = Σ bases`, `cuota_iva = Σ cuotas`,
  `retención = redondeo(base_imponible × IRPF%)`,
  `total = base_imponible + cuota_iva + recargo_equivalencia − retención + suplidos`.
- Los **suplidos** (lo pagado por cuenta del cliente) van fuera de la base y de los impuestos: ver [conceptos adicionales](conceptos-adicionales.md#suplidos-v4c3).
- Redondeo a 2 decimales, mitad hacia arriba (`AlxorCore.Nucleo.Comun.Redondeo`).
- **Decimales de los precios.** 4 en el artículo, su histórico, sus proveedores y las tarifas (`numeric(14,4)`, `Redondeo.Precio`), y 6 en las líneas de los
  documentos (`numeric(18,6)`, `Redondeo.PrecioLinea`). Se redondea al crear el dato, así que lo calculado y lo guardado coinciden. Los importes (base, cuota, total)
  siguen yendo a 2. Los PDF imprimen el precio con sus decimales: 2 como mínimo y hasta 6 (`Redondeo.FormatearPrecio`).

### En otra moneda (V2d2b)

Una factura en dólares, libras… guarda las dos cuentas. La **suya** es la que se le cobra al cliente: precio, base, cuotas y total en su moneda (`*_divisa`), que cuadran entre sí al céntimo. En
**euros** (`Base`, `CuotaIva`, `Total`…, los campos de siempre) está lo que se declara y se contabiliza: la base de cada línea es lo que vale la suya al cambio de la factura, y sobre ella se calcula el IVA.
Así todo lo que ya leía una factura —303, 390, 347, 349, SII, VeriFactu, asientos, cartera, comisiones, informes— la ve en euros sin saber que iba en otra moneda.

- `Divisa`, `Cambio` (los euros que vale una unidad) y `CambioPactado` van en la factura y no cambian. El cambio es el del día de la operación o el acordado.
- **Vencimientos**: se escriben en la moneda de la factura y suman su total; en euros, el último se lleva los céntimos que sobren, para que sumen justo el de euros.
- **Impreso**: los importes con su código, y debajo el **contravalor en euros** con el cambio y el cuadro de impuestos. La cuota del IVA tiene que ir siempre en euros (art. 12 del Reglamento de
  facturación). El QR y la huella van con el total en euros.
- **Factura electrónica**: `InvoiceCurrencyCode` con la moneda, `TaxCurrencyCode` en euros y `ExchangeRateDetails` con el cambio y su fecha.
- **Rectificativa y anulación**: en la moneda de la que corrigen y a su cambio.
- **Lo que se debe en euros** (el impuesto de los envases de plástico) se cobra por lo que valga exactamente, sin pasar dos veces por el cambio.
- Si el albarán se había **contabilizado al entregar** (4309) a otro cambio, el asiento de la factura salda lo reconocido y la diferencia queda en la cuenta de ventas: se ha vendido por lo que dice la factura.
- **Al cobrarla** se escribe lo que ha pagado el cliente en su moneda y los euros que han entrado; la diferencia de cambio se guarda aparte («Cobros en otra moneda», en `tesoreria.md`).
- Una factura en otra moneda no va en una remesa de recibos: se domicilian en euros.

De dónde sale la moneda y el cambio, y qué pasa en los documentos anteriores: «En la moneda del cliente», en `ventas.md`.

### Recargo de equivalencia

Cuando el cliente es un **minorista en régimen de recargo de equivalencia**, cada línea añade su
**recargo** según su tipo de IVA (21 % → 5,2 %; 10 % → 1,4 %; 4 % → 0,5 %; el mapeo vive en
`Impuesto.RecargoEquivalencia`, o en el tipo de IVA de la empresa). La línea congela
`porcentaje_recargo` y `cuota_recargo`; la factura guarda `recargo_equivalencia` y `recargo_total`, y
el recargo suma al total. Aparece en el PDF y en el desglose del registro VeriFactu
(`TipoRecargoEquivalencia` / `CuotaRecargoEquivalencia`).

**Quién lo decide.** La ficha del cliente (`Cliente.RecargoEquivalencia`). `EmitirFactura` aplica
`comando.RecargoEquivalencia || ficha`: el comando puede añadirlo a un cliente sin la marca, pero no
quitárselo a uno que la tiene. Así lo heredan todos los caminos que facturan (pedido, presupuesto,
recurrente, proyecto). El ticket (`EmitirTicket`) con cliente toma el de su ficha (sobre la base
desglosada del precio con IVA: el recargo se suma al precio de estantería); el de contado no lo lleva.
La rectificativa lleva el de la original o, si la original no lo llevaba, el de la ficha.

**Qué líneas lo llevan.** Solo las entregas de bienes sujetas y no exentas (art. 156 LIVA):

| Línea | Recargo |
|---|---|
| Artículo de tipo `Bien`, o línea libre | sí |
| Artículo de tipo `Servicio` | no |
| Artículo marcado «Sin recargo de equivalencia» en su ficha | no |
| Línea libre con `Servicio = true` (p. ej. la mano de obra al facturar un proyecto) | no |
| Línea con IVA 0 (exenta, ISP, no sujeta) | no |
| Cargo de documento (portes…) | sí, si su IVA no es 0 |

`GET /impuestos` publica `recargoEquivalencia` (el % de cada tipo) para que las pantallas calculen el
total en vivo. Las fichas de cliente de las dos interfaces exponen el campo; en la factura, la casilla
queda marcada y bloqueada si el cliente está en el régimen.

### Impuesto de los envases de plástico

Lo repercute quien **fabrica** el envase, en su primera venta en España (`PlasticoEnVentas`). Las fichas del
[artículo y del cliente](catalogo.md#impuesto-de-los-envases-de-plástico-a7f) dicen qué lleva y cómo tributa.

- **En la factura** se añade sola una línea por cada tipo de IVA: los kilos no reciclados (tres decimales) × 0,45 €. Lleva el IVA y el
  recargo de la mercancía, porque el impuesto forma parte de su base. No le afectan los descuentos, no da comisión ni margen y no se puede
  escribir a mano: al copiar o rectificar una factura se quita y se vuelve a calcular.
- **Incluido en el precio**: con el ajuste `ventas.impuesto_plastico_aparte` apagado no hay línea, y la factura dice cuánto incluye el precio. El
  ticket va siempre así.
- **Presupuesto y pedido** avisan de lo que se añadirá en la factura (`mencionPlastico`); su total es sin él. El albarán también lo dice.
- **Lo que no tributa** sale en la factura con sus kilos y el artículo de la ley (art. 82.9). Por los envases comprados solo se dice algo si el
  cliente lo pide.
- Cada línea guarda el plástico con el que se vendió (`linea.plastico`; en un kit, el de cada componente): la rectificativa usa ese, aunque la
  ficha haya cambiado. Los documentos anteriores al 1/1/2023 no llevan impuesto.
- **Contabilidad**: la línea va a la `4755`, no a ingresos (ver [Contabilidad](contabilidad.md#impuesto-de-los-envases-de-plástico-a7f)).
- `POST /precios-venta` devuelve `kgPlastico`, los kilos por unidad que la factura añadirá, para enseñar el total antes de guardar.

Migración `PlasticoEnVentas`. Pruebas: `PlasticoDocumentoTests` e `ImpuestoPlasticoTests`.

## Invariantes (probadas)

- **F1 — Numeración correlativa sin huecos**: el número se toma al guardar, en la misma transacción que la
  factura y con un turno por [serie](numeracion-series.md).
- **F2 — Inmutabilidad**: una factura emitida no expone métodos de modificación ni borrado.
- **F3 — Cuadre de importes**: cálculo por línea con redondeo consistente.
- **F4 — Datos congelados**: la factura guarda copia del cliente (nombre, NIF, dirección) y de las
  líneas (descripción, precio, IVA).
- **F4b — La identificación fiscal del cliente** (V2d4): su NIF; si está en otro Estado de la Unión, su **NIF-IVA**, que es obligatorio en una entrega
  intracomunitaria (Reglamento de facturación, art. 6.1.d); y si es de fuera de la Unión, el que le da su país. Lo elige `ClienteDto.NifEnDocumentos()` y lo
  llevan también el presupuesto, el pedido, el albarán y la carta de porte. En el impreso sale con su rótulo, «NIF» o «NIF-IVA»; si la factura a otro Estado va
  sin IVA, el emisor también sale con su NIF-IVA (`ES…`). En VeriFactu y en el SII va como `IDOtro` con su país y su tipo (`IdentificacionDocumento`: 02,
  NIF-IVA; 04, documento de su país). Si el cliente no tiene ninguno, se avisa al calcular la factura, en la propuesta de facturación en bloque y al
  emitirla. Una rectificativa de una factura que salió sin él lleva el que tenga ahora la ficha.
- **F5 — Fechas coherentes**: `fecha_operación ≤ fecha_emisión`; el ejercicio se deriva de la emisión. La fecha en que se **devenga el IVA**
  (`fecha_devengo`) decide en qué declaración va: ver [Informes](informes.md#a-qué-periodo-va-cada-venta-v1b2). Si la operación fue otro día, su
  fecha va en el impreso, en el registro de VeriFactu (`FechaOperacion`) y en la Facturae (`OperationDate`).

## VeriFactu (huella, encadenamiento y QR)

Al emitir cualquier factura o ticket se genera su **registro de alta VeriFactu** (RD 1007/2023,
Orden HAC/1177/2024):

- **Huella** = `SHA-256` (hex mayúsculas) de la cadena canónica de campos en el orden que fija la
  AEAT: `IDEmisorFactura`, `NumSerieFactura`, `FechaExpedicionFactura`, `TipoFactura` (F1 ordinaria /
  F2 simplificada / R1 a R5 rectificativa), `CuotaTotal`, `ImporteTotal`, `Huella` (la anterior) y
  `FechaHoraHusoGenRegistro`. El cálculo vive en `AlxorCore.Facturacion.Dominio.Verifactu`.
- **Importes**: `CuotaTotal` es el IVA más el recargo de equivalencia, e `ImporteTotal` la base más esa cuota. La retención de IRPF no se resta: es
  un modo de cobrar, no parte de la venta, así que en una factura con retención el importe declarado es mayor que el que paga el cliente. Son los
  mismos en la huella, el XML y el QR, y se guardan en `cuota_registrada` e `importe_registrado`. Los registros hechos antes de estas columnas las
  tienen vacías y siguen mostrando lo que declararon, para que su huella y su QR cuadren.
- **Hora y huso**: el registro declara la hora de la empresa con su huso (`2026-07-23T00:30:00+02:00`), la misma en la huella y en el
  XML. El instante se guarda en UTC y el huso aparte (`huso_gen_registro` y `huso_anulacion`, en minutos), así que la huella se puede volver
  a calcular siempre. Los registros anteriores a esta columna se declararon en UTC (huso 0) y siguen siendo válidos.
- **Encadenamiento**: cada registro incluye la **huella del registro anterior** de la empresa
  (`huella_anterior`), formando una cadena inalterable con las altas **y** las anulaciones. Cada uno es una fila de
  `registro_facturacion` con su puesto en la cadena (`orden`, único por empresa), la factura del anterior y el fichero tal como se remite (`xml`).
  Una vez guardado no cambia. Los registros de las facturas anteriores a esta tabla se pasaron a ella en el orden en que se generaron, sin fichero:
  se escribe al pedirlo con los importes que declararon.
- **Sin bifurcaciones**: leer el último registro (`IRepositorioRegistros.UltimoAsync`) toma un bloqueo de transacción
  por empresa (`pg_advisory_xact_lock`) que dura hasta que el caso de uso guarda el nuevo registro.
  Dos emisiones o anulaciones simultáneas se encadenan una tras otra en lugar de colgar las dos del
  mismo registro.
- **Anulación**: su huella sigue la cadena oficial de la AEAT — `IDEmisorFacturaAnulada`,
  `NumSerieFacturaAnulada`, `FechaExpedicionFacturaAnulada`, `Huella` (la anterior) y
  `FechaHoraHusoGenRegistro` — y guarda la huella anterior en `huella_anterior_anulacion`. Los tests
  reproducen los ejemplos oficiales de la AEAT (dos altas encadenadas y una anulación).
- **QR y leyenda según la modalidad de la empresa** (`Empresa.ModalidadFacturacion`, ver
  `organizacion.md`), en la factura A4 y en el ticket de 80 mm:

  | Modalidad | QR de cotejo | Leyenda «VERI\*FACTU» |
  |---|---|---|
  | `NoVerifactu` (por defecto) | Sí, servicio `ValidarQRNoVerifactu` | No |
  | `Verifactu` | Sí, servicio `ValidarQR` | Sí («Factura verificable en la sede electrónica de la AEAT · VERI\*FACTU») |
  | `Sii` | No (fuera del reglamento de sistemas de facturación) | No |

  El QR mide 32 mm sin contar su margen blanco (la Orden pide entre 30 y 40) y va arriba, antes que el contenido, con el rótulo «QR
  tributario:» encima.
- Campos en `factura`: `huella`, `huella_anterior`, `fecha_hora_gen_registro`, `registro_de_pruebas`, `huella_anulacion`,
  `huella_anterior_anulacion` y `fecha_hora_anulacion`. El DTO de la factura los expone y la ficha de
  la UI clásica muestra también el registro de anulación.

### El registro en el formato de la AEAT

`GET /facturas/{id}/verifactu.xml` descarga el registro de alta, y con `?anulacion=true` el de anulación, con el formato oficial
(`SuministroInformacion.xsd`, incluido en el programa). Lo genera `RegistradorFacturas` al expedir o anular, en la misma transacción que la factura:

- **Contenido** (`ContenidoRegistro`): cada línea va al desglose por impuesto (01 IVA, 02 IPSI, 03 IGIC), clave de régimen, calificación y tipo. La
  clave y la calificación las da el tipo de IVA (ver «Cómo se declara» en `catalogo.md`) y, en las operaciones con otros países, que la línea sea un bien
  o un servicio (`linea_factura.es_servicio`, que se congela al emitir). Un servicio que se localiza en Canarias, Ceuta o Melilla va con la clave 08 y N2.
  Los conceptos adicionales y el impuesto de los envases se declaran con lo que se vende. En bienes usados y agencias de viajes la base y la cuota van a
  cero y el total es el de la factura. Los suplidos, la retención y el recargo financiero no se declaran.
- **Tipo de factura**: F1, F2, F3 y R1 a R5. Una factura completa a quien no da su NIF (RD 1619/2012, art. 6.1.d) se declara como F2 con la marca
  `FacturaSinIdentifDestinatarioArt61d`, y su rectificativa como R5.
- **Programa**: `Verifactu:Fabricante` (nombre y NIF de quien lo fabrica) en `appsettings.json`.
- **Comprobaciones** (`ReglasRegistro`): lo que la AEAT rechazaría. En una empresa en `Verifactu` impiden expedir la factura, sin gastar número, y la
  vista previa las avisa; en las demás no impiden nada. También se comprueba el fichero con el esquema.

  | Código | Motivo |
  |---|---|
  | `verifactu.numero` | La serie tiene letras con acento u otros signos que la AEAT no admite, o el número pasa de 60. |
  | `verifactu.fecha_posterior`, `verifactu.fecha_anterior`, `verifactu.fecha_operacion` | Fecha futura, anterior al 28/10/2024, u operación posterior a la expedición. |
  | `verifactu.cliente_sin_nif`, `verifactu.sin_destinatario`, `verifactu.nif_destinatario`, `verifactu.nif_emisor` | Falta el NIF de quien no es particular, no es válido o es el de la empresa. |
  | `verifactu.nif_iva` | Entrega intracomunitaria exenta a un cliente sin NIF-IVA. |
  | `verifactu.tipo_iva`, `verifactu.recargo` | Tipo de IVA o recargo que no existe en esa fecha. |
  | `verifactu.limite_simplificada`, `verifactu.inversion_sin_destinatario`, `verifactu.impago_extranjero`, `verifactu.cobro_terceros`, `verifactu.compensacion_agraria`, `verifactu.desgloses` | Otras combinaciones que no admite. |
  | `verifactu.formato` | El fichero no cumple el esquema. |

- **La cadena, antes de encadenar**: si el último registro no conserva su huella o está fechado más de un minuto después de la hora actual, se avisa.
  Nunca impide facturar (Orden HAC/1177/2024, art. 7).
- La factura guarda con qué modalidad se expidió (`modalidad_registro`): su QR y su leyenda no cambian si la empresa cambia después de modalidad.

- **Entorno de pruebas**: una factura expedida mientras la empresa remite en pruebas lleva `registro_de_pruebas`. Su QR apunta al servicio de cotejo de pruebas y se imprime
  «VERI\*FACTU · PRUEBAS» con «Documento de prueba, sin efectos fiscales».

La remisión a la AEAT, sus respuestas y la corrección de los rechazos están en [VERI\*FACTU](verifactu.md). La lista de facturas indica en qué punto está cada una.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/facturas/nueva?clienteId=` | permiso `factura.emitir` | Lo habitual del cliente y lo que se le puede facturar: sus albaranes, sus pedidos y sus presupuestos. |
| `POST` | `/facturas/prever` | permiso `factura.emitir` | Cómo quedaría, con las mismas comprobaciones que al emitirla. No guarda nada ni gasta número. |
| `POST` | `/facturas` | permiso `factura.emitir` | Emite una factura. **201**. Si por su importe la tiene que aprobar otra persona, responde con la solicitud y se emite al aprobarla. |
| `GET` | `/facturas` | permiso `factura.leer` | Lista de facturas de la empresa. |
| `GET` | `/facturas/buscar` | permiso `factura.leer` | Búsqueda paginada: `texto` (nº/cliente/NIF), `estado`, `desde`/`hasta`, `importeMin`/`importeMax`, `clienteId`, `pagina`, `tamanoPagina`. |
| `GET` | `/facturas/lista` | permiso `factura.leer` | La lista de la pantalla, filtrada en la base de datos y con lo que se ha cobrado de cada una: `desde`, `hasta`, `clienteId`, `comercialId`, `tipo`, `situacion`, `sinEnviar`, `texto`. Hasta 1.000; `hayMas` dice si se han quedado fuera. |
| `GET` | `/facturas/{id}` | permiso `factura.leer` | Factura con sus líneas. |
| `GET` | `/facturas/{id}/cobro` | permiso `factura.leer` | Lo pendiente de cada vencimiento, la remesa en la que va y los cobros. |
| `PUT` | `/facturas/{id}/gestion` | permiso `factura.emitir` | Cambia lo que no se declara: referencia, notas internas, forma de pago, cuenta de cobro y vencimientos. |
| `GET` | `/facturas/{id}/vencimientos/propuesta` | permiso `factura.leer` | Los vencimientos y la cuenta que daría otra forma de pago (`formaPagoId`). |
| `GET` | `/facturas/rectificar/propuesta?ids=` | permiso `factura.emitir` | Cómo están hoy una o varias facturas, línea a línea, para corregirlas. |
| `POST` | `/facturas/rectificar/prever` | permiso `factura.emitir` | Cómo saldría la rectificativa: líneas, importes, reparto y avisos. No guarda nada ni gasta número. |
| `POST` | `/facturas/rectificar` | permiso `factura.emitir` | Emite una rectificativa de una o varias facturas, entera o solo con lo que cambia (`Metodo`). **201** |
| `POST` | `/facturas/{id}/rectificar` | permiso `factura.emitir` | Emite una rectificativa que ocupa el lugar de esa factura. **201** |
| `POST` | `/facturas/{id}/anular` | permiso `factura.emitir` | Anula la factura (motivo obligatorio). **409** si tiene cobros, si es una rectificativa o si ya se ha corregido. |

## La factura en pantalla

**Ventas › Facturas** abre cada factura a página completa (`/facturas/{id}`), con pestañas:

- **Factura**: destinatario, fechas, comercial, forma de pago, cuándo se le envió y a quién, las líneas agrupadas por el albarán y el pedido de los que salen, los
  impuestos por tipo, los centros de coste y las menciones. Si es una rectificativa, a cuál corrige y por qué.
- **Vencimientos y cobros**: en qué está cada plazo (por cobrar, vencido, cobrado, o en qué remesa va) y los cobros, que se apuntan y se deshacen ahí mismo.
- **Entrega**, **Documentos relacionados** (la traza entera), **Registro fiscal** (huella, la anterior, la de su anulación y el QR) y **Notas**.

La lista se filtra en el servidor por situación, tipo, comercial, fechas y texto (número, cliente, NIF, referencia, pedidos, albaranes y lo que se vendió), y suma el
total y lo pendiente sin contar anuladas ni rectificadas.

### Hacer una factura nueva

**Ventas › Facturas › Nueva factura** (`/facturas/nuevo`) la escribe a página completa. Al elegir el cliente ofrece todo lo que se le puede facturar y en la misma factura
caben **líneas de varios documentos y líneas nuevas**:

| De un… | Se factura | Precio | Mercancía |
|---|---|---|---|
| Albarán | Lo que queda por facturar de cada línea | El del albarán: ya se entregó a ese | Ya salió |
| Pedido confirmado | Lo que queda por servir | El del pedido, o el que se ponga si la tarifa deja cambiarlo | Sale con la factura y se libera lo que tenía reservado |
| Presupuesto abierto | Lo que queda del presupuesto | El que se ofreció | Sale con la factura |
| Línea nueva | Lo que se escriba | El que le toca al cliente | Sale con la factura |

- Cada línea guarda de qué documento sale (`AlbaranId`, `PedidoId`, `PresupuestoId` y su línea), así que la traza y lo pendiente cuadran solos. Al anular la factura todo vuelve a
  estar por facturar.
- **Cabecera**: si sus documentos coinciden en la forma de pago, el almacén, el envío, el transportista, el comercial o el centro de coste, se pone esa; si no, la de la ficha del
  cliente. Si se cobran de forma distinta hay que decir cómo se cobra (`factura.formas_pago`). Lo que se escribe en la factura manda siempre.
- **Cargos**: a los de la factura se suman los de cada documento, sobre lo que se factura de él. Los de importe fijo se cobran una sola vez por documento y, si lo que se factura es una
  parte, se puede dejar para otra (`SinCargosFijosDe`). Un cargo que va dentro del precio no entra en lo que ya se entregó.
- **Fechas**: la operación es del día de la última entrega y no se mezclan entregas de meses distintos (art. 13 del Reglamento de facturación).
- **Vencimientos y cuenta de cobro**: los que dan la forma de pago y los días del cliente, o los que se escriban, con las mismas reglas que en una factura emitida.
- **Totales**: los calcula el servidor a cada cambio (`/facturas/prever`), y con ellos la serie, los avisos de riesgo, lo que impide emitirla y si la tiene que aprobar otra persona.
  La pantalla manda al emitir el total que enseñaba (`TotalPrevisto`): si ya no es ese porque alguien ha cambiado algo, no se emite (409 `factura.total_distinto`).
- Se emite solo con su botón: como no se puede borrar, no vale Ctrl + S.

Se puede abrir con algo puesto: `?cliente=`, `?albaran=` (uno o varios, separados por comas), `?pedido=`, `?presupuesto=` o `?copia=`. **Copiar** una factura toma los precios de hoy de
los artículos y vuelve a poner sus conceptos adicionales con su acreedor, su cuenta y su comisión (los que iban dentro del precio o solo en el coste, por lo que sumaban); si la copiada está **anulada**, recupera sus líneas de los mismos documentos, que vuelven a estar por facturar. Desde **Facturar** en un albarán,
«Añadir línea a la factura» trae aquí lo elegido.

Lo que recibe un cliente y paga otro se factura al que paga, y en cada línea consta quién lo recibió. En la factura nueva, el diálogo de recuperar deja ver solo lo de una tienda.
Ver «Se entrega a uno y se factura a otro» en `ventas.md`.

### Rectificar en pantalla

**Rectificar**, en la ficha de la factura o con una o varias marcadas en la lista, abre `/facturas/{id}/rectificar`. En **Corrección** están las líneas como quedan hoy, para cambiar
lo que esté mal, y debajo lo que valen, lo que valdrán y la diferencia. **Vista previa** enseña la rectificativa tal como se va a emitir, con lo que le toca a cada factura. La original
y la rectificativa se enlazan la una a la otra en la ficha y en la lista.

### Lo que se puede cambiar de una factura emitida

Lo que se declara no se toca: para eso está la rectificativa. Sí se cambia lo que solo afecta a cobrarla o a encontrarla (`GestionFacturas`):

- **Vencimientos**: otras fechas, otros importes, más o menos plazos (hasta 60). Entre todos suman lo mismo que la factura y ninguno es anterior a ella. Los que ya van
  en una **remesa** se quedan como están: es el recibo que tiene el banco. Cambian con ellos la cartera, la previsión y lo que se puede llevar a una remesa.
- **Forma de pago**: al elegir otra se proponen sus vencimientos, con los días de pago del cliente, y si hay que decirle una cuenta.
- **Cuenta de cobro**: dónde tiene que ingresar el cliente. Al emitir se pone sola la de sus condiciones en la empresa o la predeterminada, y si la empresa no tiene
  cuentas en Tesorería, la de sus datos. No se le dice ninguna si no paga ingresando (recibo domiciliado, efectivo, tarjeta, pagaré). Queda copiada en la factura y sale
  en el PDF («Ingresar en») y en la factura electrónica, que lleva también cada vencimiento con su medio de pago.
- **Referencia del cliente**: el número con el que la busca él.
- **Notas internas**: no se imprimen ni salen de la empresa. Es lo único que se puede cambiar de una factura anulada o rectificada.

Una rectificativa se queda con la cuenta de la que sustituye. Enviar la factura por correo, sola o con otras, anota el día y a qué direcciones fue; las que faltan por
enviar tienen su filtro en la lista.

## Rectificativas

Una **factura rectificativa** corrige a otra (invariante **F6**), lleva su propia serie (por defecto `R`) y genera su registro **VeriFactu** encadenado. Se puede rectificar
cualquiera que esté **emitida**, una factura, un ticket u otra rectificativa, de dos formas (`MetodoRectificacion`):

| | Solo lo que cambia (`Diferencias`) | La factura entera otra vez (`Sustitucion`) |
|---|---|---|
| Qué lleva | Las diferencias: lo que se quita, en negativo; lo que se añade, en positivo | Todas las líneas como deben quedar |
| La original | **Sigue valiendo**, con lo que le quite o le ponga la rectificativa | Queda `Rectificada`: la nueva ocupa su lugar |
| Cuántas corrige | Una o varias del mismo cliente (RD 1619/2012, art. 15.4) | Una |
| Lo que se debe | Lo que baja se descuenta de lo que falte por cobrar de las corregidas y el resto queda **a favor del cliente**. Lo que sube se cobra aparte | Los cobros y los plazos pasan a la nueva |
| Datos del cliente | No los cambia (`rectificativa.datos_cliente`) | Con esa causa, los de su ficha de hoy |

La pantalla propone la primera para lo que se acuerda después de vender (devoluciones, descuentos, precios) y la segunda para los errores. Se puede elegir la otra.

**Motivo de la rectificación** (`CausaRectificacion`) decide con qué clave se declara y en qué trimestre va la diferencia (`ReglasRectificacion`):

| Causa | Clave | En qué declaración va |
|---|---|---|
| Devolución de mercancía o de envases, descuento posterior, cambio de precio, venta sin efecto (LIVA art. 80) | R1 | La del día en que se rectifica |
| Tipo o régimen de IVA mal aplicado (error de derecho) | R1 | La del día en que se rectifica |
| Cantidad, precio o descuento equivocados; datos del cliente; otra | R4 | Si baja la cuota, la del día en que se rectifica; si la sube, la de la original (LIVA art. 89.Cinco), y se avisa si ya se presentó |
| Cualquiera, en un ticket | R5 | Según la causa |

- La clave se puede cambiar entre R1 y R4. R2 y R3 (concurso e incobrables) no corrigen la venta y no se eligen aquí: ver [el IVA de los impagados](iva-impagados.md).
- La causa «Otra» hay que explicarla (`rectificativa.sin_motivo`); en las demás la explicación es optativa.
- Con «Datos del cliente equivocados» sale con los que tenga hoy su ficha. En las demás, con los de la original.
- Lleva como **fecha de operación** la de la original, como pide la AEAT, y no puede tener una fecha anterior a la suya (`rectificativa.fecha_anterior`).
- Respeta el **cierre de periodos** de las rectificativas (`rectificativa.periodo_bloqueado`).
- Si han pasado más de **cuatro años** se avisa (LIVA art. 89.Uno), pero se deja emitir.
- Guarda cómo era la original (`Rectificadas`: número, fechas, cliente e importes): es lo que hay que decir de ella.
- Lo que no se puede emitir se rechaza **antes de numerar**, para no dejar huecos en la serie.

**Qué se dice de ella:**

- **Impreso**: a cuál corrige, por qué y el **importe de la rectificación** (base, IVA y total), que es obligatorio al sustituir (RD 1619/2012, art. 15.5).
  Si corrige varias, las nombra a todas con lo que le toca a cada una.
- **VeriFactu** y **SII**: `TipoRectificativa` S con `ImporteRectificacion`, o I sin él, y `FacturasRectificadas`. La de un ticket (R5), sin destinatario.
- **Facturae**: el bloque `Corrective` con el código de su causa y el trimestre en que se declaró la original.
- **349**: si la original se declaró en otro trimestre, un registro de rectificación (ver [modelo 349](modelo-349.md)).

**Solo lo que cambia:**

- Se dice **cómo debe quedar** cada línea y el programa escribe la diferencia (`FacturaVigente`): si solo cambia la cantidad, una línea con lo que falta o sobra; si cambian el precio,
  el descuento o el IVA, quita la que había y pone la buena. Cada línea guarda qué factura y qué línea corrige (`RectificaFacturaId`, `RectificaLineaId`).
- Una factura se puede corregir así **tantas veces como haga falta**: cada una parte de cómo la dejaron las anteriores. Mientras tenga alguna, no se anula ni se sustituye entera
  (`factura.corregida`, `rectificativa.ya_corregida`), y la que solo lleva diferencias no se corrige a sí misma: se vuelve a corregir la factura (`rectificativa.es_diferencia`).
- Se pueden añadir **artículos que faltaban**, con el IVA del régimen del cliente, y **descuentos** en euros o en %, de una factura o de todas las que se corrigen. Uno de todas
  (un rápel) se reparte por lo que queda en cada una con ese IVA (`RepartoRectificacion`); si llevan varios, la pantalla lo parte entre ellos.
- **Ninguna queda en negativo**, ni en total ni con uno de sus IVA (`rectificativa.quita_de_mas`): no se devuelve un IVA que no se ha cobrado.
- Varias facturas juntas tienen que ser del mismo cliente, moneda, cambio y retención, y todas tickets o ninguna. Si la corrección sube la cuota por un error y son de trimestres distintos,
  va cada una por su lado (`rectificativa.varios_periodos`).
- **La mercancía** que se quita vuelve al almacén, a su lote, salvo que se diga que no vuelve (`VuelveMercancia`). Un cambio de precio no la mueve. El impuesto de los envases de plástico
  se devuelve con ellos.
- Dos personas no corrigen a la vez lo mismo: la segunda espera y ve lo que ha dejado la primera.

**Cada venta se queda en su mes.** En los impuestos, los libros, las ventas, los márgenes, las comisiones, el panel y los objetivos, la original cuenta en su fecha y la
rectificativa solo por la **diferencia**, en la suya (`EfectoDeFacturas`). Lo que ya se declaró o se cerró no cambia al corregirlo después. Si cambia de cliente, se le
quita entera a uno y se le pone entera al otro. Las que se hicieron antes de guardar la causa están como R1.

Fuera de la factura, la que va **entera** ocupa el lugar de la original en todo lo que esta había movido. La que lleva **solo lo que cambia** se suma a ella, como otra factura más:

| Dónde | Qué hace la rectificativa |
|---|---|
| Contabilidad | Encola un documento con la **diferencia** rectificativa − original (base, IVA, recargo, retención y total), con referencia «R… (rect. FA…)». Si rebaja la factura, los importes son negativos y el asiento lleva cada apunte en la columna contraria (Debe 705 y 477 / Haber 430): lo contabilizado de las dos queda igual que la rectificativa sola. Si solo cambia el texto, no hay asiento. |
| Cartera | Sus **vencimientos** copian los plazos de la original repartiendo el nuevo total en la misma proporción (un plazo ya pasado vence el día de la rectificativa). Los **cobros** de la original pasan a la rectificativa, que queda con su pendiente real; la original ya no admite cobros ni entra en remesas. Si se había cobrado más de lo que queda, la rectificativa está **a favor del cliente**: se le devuelve o se descuenta de otra (ver «Lo que el cliente tiene a favor» en [Tesorería](tesoreria.md)). |
| Existencias | Se mueve solo la **diferencia** de cantidades por artículo: si se rectifica a menos, vuelve al almacén, a la ubicación y el lote de donde salió (movimiento `DevolucionVenta`); si a más, se descuenta. Las líneas de abono (precio negativo) no cuentan como mercancía. |

Una rectificativa **no se anula** (409): se corrige con otra rectificativa.

## Anulación

Anular no borra la factura (ley antifraude): pasa a `Anulada`, guarda el motivo y genera el registro
de anulación VeriFactu encadenado. Además **deshace lo que hizo su emisión**:

- **Contabilidad**: si ya estaba asentada, genera el **contrasiento** (origen `Anulacion`); si seguía
  pendiente de contabilizar, la saca de pendientes. Sirve igual para facturas y tickets.
- **Existencias**: devuelve lo que la factura sacó —no lo entregado antes con albarán— a la ubicación y el lote de donde salió (`DevolucionVenta`, motivo «Anulación de FA…»).
- **Cartera**: una factura anulada no está en la cartera, ni en el riesgo del cliente, ni en la
  previsión; no admite cobros y las remesas SEPA y el Cuaderno 19 la omiten. Si algún plazo suyo va en
  una remesa **generada** (que el banco aún puede cargar), no se anula (409 `factura.en_remesa`):
  primero se anula la remesa o se devuelven sus adeudos.
- **Pedido de venta**: lo que facturó vuelve a estar pendiente de facturar (ver `ventas.md`). Si era una
  venta directa, la mercancía que volvió al almacén se vuelve a reservar para el pedido.
- **Presupuesto**: si la factura salió de un presupuesto, este vuelve a estar pendiente, como antes de aceptarlo.
- **Proyecto**: si la factura salió de un proyecto, se desenlaza (`FacturaId` e `ImporteFacturado` a
  cero) y se puede volver a facturar (`IProyectosFacturacion.LiberarFacturaAsync`).

Una factura **con cobros no se anula** (409 «Deshaz los cobros antes de anularla, o emite una
rectificativa»): en su ficha se listan los cobros con un botón **Deshacer** (`DELETE
/tesoreria/movimientos/{id}`), y una vez deshechos se puede anular. Lo mismo vale para un ticket
cobrado al momento.

## Tickets (factura simplificada) — TPV

Un **ticket** es una **factura simplificada** (art. 4/7 RD 1619/2012): misma tabla `factura` con
`tipo_factura = Simplificada`, **sin retención de IRPF**, con el **destinatario opcional** (si no se
identifica se congela como *"Cliente de contado"* y `cliente_id` queda nulo) y con **tope de importe**
(`Factura.TicketImporteMaximo` = 3.000 €; por encima obliga a factura ordinaria). Usa su propia
**serie** (`T` por defecto) y, al ser una factura más, aparece en listados, cobros y libros de IVA.

El caso de uso `EmitirTicket` comparte con la emisión ordinaria la resolución de líneas y la
numeración correlativa. La pantalla, el cobro, los tickets a medias, cuándo hay que hacer factura y la
API están en `puesto-de-venta.md`. El PDF de un ticket se genera en **formato rollo de 80 mm** (el resto
de facturas, en A4 salvo que se pida `?rollo=true`) con el mismo endpoint `GET /facturas/{id}/pdf`.

Cada línea lleva el precio y el descuento del cliente que se elija o, sin cliente, los de la tarifa por defecto (ver
`tarifas.md`). El precio de la etiqueta (con IVA, a dos decimales) se multiplica por la cantidad y después se descuenta. Con cliente, el
ticket imprime su nombre y su NIF, y el recargo de equivalencia si lo lleva.

Un ticket se puede cambiar después por una **factura completa** (clave F3), que no vuelve a contar ni la venta ni su IVA. Cómo se hace, cómo se corrige y cómo se
declara está en `puesto-de-venta.md`, en «Hacer factura de un ticket».

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `POST` | `/tickets` | permiso `factura.emitir` | Emite un ticket (factura simplificada). **201** |

## Facturas periódicas

Lo que se factura cada cierto tiempo (mantenimientos, alquileres, ventas a plazos) sale solo cuando toca, como una factura normal. Ver `facturas-periodicas.md`.

Una factura puede decir el **periodo que factura** (`periodoDesde`, `periodoHasta`; los dos o ninguno: `factura.periodo_a_medias`, `factura.periodo_al_reves`). Se imprime y va en la factura electrónica.

## Presupuestos (oferta → factura)

El presupuesto, sus estados, sus versiones y su API están en `ventas.md`. Aquí, lo que toca a la factura:

- **Aceptar facturando** (`POST /presupuestos/{id}/aceptar`): `AceptarPresupuesto` construye un `EmitirFacturaComando` con sus líneas, sus cargos y su cabecera y **reutiliza el caso de
  uso de emisión** (`EmitirFactura`), de modo que la factura aplica todos los invariantes fiscales (numeración correlativa, congelado de datos, VeriFactu, F1–F5). El presupuesto
  queda `Aceptado` con su `factura_id`. Se pueden indicar la **serie**, el **vencimiento** y la fecha.
- **Aceptarlo así es siempre entero**: con algo suyo en un pedido o en un albarán ya no se puede. Para facturar una parte, o varios a la vez, se recuperan sus líneas en una factura
  nueva (ver «Hacer una factura nueva»).
- **Reabrir**: vuelve a estar pendiente, como antes de aceptarlo, si se anula esa factura.
- Su **PDF** deja claro que no es una factura: sin numeración fiscal ni VeriFactu, y con el día hasta el que vale.

## Referencia externa y observaciones

La cabecera de factura admite dos textos libres, pensados para el día a día de la emisión:

- **Referencia** (`referencia`, máx. 60): número de pedido del cliente, nº de contrato u otra
  referencia externa con la que el cliente identifica el documento. Se imprime como línea *Ref.:*
  en la cabecera del PDF, junto al vencimiento.
- **Observaciones** (`observaciones`, máx. 1000): nota al pie del documento (condiciones,
  aclaraciones). Se imprime en un bloque propio antes de la mención fiscal.

Ambos se fijan con `Factura.EstablecerReferenciaObservaciones`, que recorta y normaliza (trim,
`null` si quedan vacíos). Viajan en `EmitirFacturaComando` (opcionales, compatibles hacia atrás),
se exponen en `FacturaDto` y se escriben en la factura nueva. Si sale de albaranes, pedidos o
presupuestos, se proponen las suyas.

## Comercial de la venta

La factura guarda el **comercial/agente** al que se atribuye la venta, congelado al emitir
(`ComercialId` + `ComercialNombre`, vía `Factura.EstablecerComercial`). Se resuelve en este orden:

1. el comercial indicado en `EmitirFacturaComando.ComercialId`, si viene;
2. en su defecto, el **comercial habitual del cliente** (`Cliente.ComercialId`);
3. si no hay ninguno, la factura queda sin comercial.

El nombre se copia del maestro de comerciales en el momento de emitir, de modo que el documento y
los listados muestran quién vendió aunque después cambie el comercial del cliente o su nombre. La
**liquidación de comisiones** usa este dato congelado de la factura y solo cae al comercial actual
del cliente en facturas antiguas que aún no lo tienen (compatibilidad hacia atrás). En la factura
nueva se puede elegir otro, o ninguno; el PDF imprime una
línea *Comercial* en la cabecera y la ficha de la factura lo muestra junto a la referencia.

## Almacén de salida y dirección de envío

La factura guarda, como dimensión **logística** (no fiscal, no altera importes):

- **Almacén de salida** (`AlmacenId` + `AlmacenNombre`): el almacén desde el que se expide la
  mercancía. El nombre se congela al emitir resolviéndolo por el puerto
  `IConsultaAlmacenes` (lo publica Inventario; Facturación no depende de ese módulo). Si el id no
  corresponde a un almacén de la empresa, la factura queda sin almacén.
- **Dirección de envío** (`DireccionEnvio`, máx. 300): lugar de entrega cuando difiere de la
  dirección fiscal del cliente (texto libre congelado). Vacía = se entrega en la dirección fiscal.

Ambos se fijan con `Factura.EstablecerEnvio` y viajan en `EmitirFacturaComando`
(`AlmacenId`, `DireccionEnvio`). El PDF imprime el *Almacén* en la cabecera y un bloque *Enviar a*
bajo el cliente; en la factura nueva se elige el almacén y la dirección, entre las del cliente o
escribiéndola, y la ficha los muestra en **Entrega**.

## Condición de entrega: Incoterm, transportista y portes

La factura recoge las condiciones de **expedición** (informativas en el documento; no alteran importes):

- **Incoterm** (`Incoterm`): condición de entrega **Incoterms 2020** (EXW, FCA, FAS, FOB, CFR, CIF,
  CPT, CIP, DAP, DPU, DDP). Se normaliza (mayúsculas) y se valida contra esa lista; un valor no
  reconocido se descarta.
- **Transportista de la expedición** (`TransportistaId` + `TransportistaNombre`): el indicado o, por
  defecto, el **transportista habitual del cliente** (`Cliente.TransportistaHabitualId`). El nombre se
  congela al emitir, vía `IRepositorioTransportistas`.
- **Portes** (`Portes`: `NoAplica` | `Pagados` | `Debidos`): quién paga el transporte. Se guarda como
  texto (conversor con parseo seguro: un valor desconocido se lee como `NoAplica`).

Se fijan con `Factura.EstablecerExpedicion` y viajan en `EmitirFacturaComando` (`Incoterm`,
`TransportistaId`, `Portes`). Si el comando no trae Incoterm o portes (`null`), se toman de la ficha
del cliente (T3a, ver `terceros.md`); `Incoterm: ""` deja la factura sin Incoterm aunque la ficha lo
tenga. La lista de Incoterms es `Nucleo.Comun.Incoterms`. El PDF imprime *Entrega*, *Transportista* y *Portes* en la cabecera; el
factura nueva los pide en **Entrega** y la ficha los muestra. El **importe** de los portes, si se
cobra, se sigue añadiendo como un **cargo** de documento (ver `conceptos-adicionales.md`), que puede ir aparte o dentro del precio.

## Régimen de IVA del cliente

Si la ficha del cliente tiene un régimen de IVA especial (intracomunitario, exportación, exento o
inversión del sujeto pasivo), la factura, el pedido y el presupuesto ponen en sus líneas **que
llevarían cuota** el tipo de IVA de la empresa de esa clase (`INTRA`, `EXPORT`, `IVA0`, `ISP` o el
primero activo de la clase). En la factura también los cargos y el abono por pronto pago. Las líneas ya
exentas o no sujetas se quedan como están. La mención legal del tipo sale en la factura. Sin un tipo
activo de esa clase el documento no se crea (`venta.regimen_iva_sin_tipo`). Lo resuelve
`RegimenIvaVenta`, y `ResolucionLineasFactura.ResolverAsync` recibe el tipo en `ivaRegimen`. Detalle en
`terceros.md` (T3b).

El **presupuesto** resuelve ahora el IVA con el catálogo de la empresa, como la factura: antes solo
admitía los cuatro tipos fijos (IVA21, IVA10, IVA4, IVA0).

## Descuento por pronto pago

La cabecera admite un **descuento por pronto pago** (`DescuentoProntoPago`, 0–100 %). Es un descuento
comercial que se aplica **en la emisión**: se traduce a una línea de **abono** «Descuento por pronto
pago (X%)» con el IVA de la primera línea de producto, de modo que reduce **base, IVA y total** por el
mismo motor que los cargos (una sola fuente de cálculo). Como los vencimientos se reparten sobre el
total, el descuento también reduce los importes de la **cartera**. El porcentaje se conserva en la
cabecera (`Factura.EstablecerProntoPago`, acotado a 0–100) para el documento: el PDF imprime *Pronto
pago: X%* en la cabecera (además de la línea de abono en el detalle) y la factura nueva pide el
porcentaje. Si el comando no lo trae (`null`), se aplica el de la ficha del cliente; `0` lo quita.
Lo mismo con las **observaciones**: `null` toma las «observaciones para documentos» de la ficha y `""`
deja la factura sin ellas. *Variante futura: pronto pago condicional (descuento solo si se cobra antes
de una fecha).*

## Persistencia

- Esquema **`facturacion`**: `factura` y `linea_factura`; `factura_recurrente` y `linea_recurrente`
  para las suscripciones; `presupuesto` y `linea_presupuesto` para las ofertas (todas con RLS por
  empresa). Las líneas editables (`linea_recurrente`, `linea_presupuesto`) mapean su clave con
  `ValueGeneratedNever`, para que al reemplazar la colección EF genere `DELETE`+`INSERT` (y no un
  `UPDATE` sobre una fila inexistente).
- La cuenta de cobro (`cuenta_cobro_id`, `cuenta_cobro_iban`, `cuenta_cobro_banco`), el envío (`enviada_en`, `enviada_a`) y las `notas_internas` van en `factura`
  (migración `GestionFactura`). Las facturas anteriores se quedan sin cuenta ni fecha de envío: no se sabe qué se les dijo.
- El presupuesto del que sale una línea (`presupuesto_id`, `linea_presupuesto_id`, `presupuesto_numero`) va en `linea_factura`, junto al del albarán y el pedido (migración
  `LineasFacturaDePresupuesto`).
- La moneda (`divisa`, `cambio` con catorce decimales, `cambio_pactado`) y sus importes (`*_divisa`, nulos si es el euro) van en `factura`, `linea_factura` y `vencimiento_factura` (migración
  `MonedaDeLosDocumentosDeVenta`).
- Índice único de número: `(empresa_id, prefijo, ejercicio, numero)`.
- Índice de barrido de vencidas: `(empresa_id, activa, proxima_emision)`.
- El repositorio ofrece escritura (`IRepositorioFacturas`) y consultas (`IConsultaFacturas`), que
  usarán Tesorería e Informes.

## Numeración

El número se toma al guardar la factura, en su misma transacción y con un turno por serie: ni se repite ni queda un hueco si algo falla. Ver [Series y numeración](numeracion-series.md).

## Tests

- **Unitarios**: cálculo de base/IVA/IRPF, redondeo, descuentos, varias líneas, y las
  validaciones (sin líneas, fechas, cantidad, IRPF), congelado de cliente.
- **Integración**: emisión de extremo a extremo, numeración correlativa, IRPF del cliente,
  listar/obtener, cliente inexistente (404) y aislamiento por empresa.

## Vencimiento desde las condiciones del cliente

Al emitir una factura, el vencimiento se resuelve en este orden: la forma de pago indicada en el
comando (la que lleve el presupuesto, el pedido o el albarán, si sale de uno) → las **condiciones del cliente en la empresa** (overlay de Terceros: forma de cobro, días y
**día fijo de mes**) → la forma de pago habitual del cliente. Si las condiciones fijan un **día fijo**
(p. ej. «a 30 días, vencimiento el día 5»), la fecha se traslada a ese día del mes (el de ese mes si
aún no ha pasado, o el del siguiente), ajustando los meses cortos. Así el vencimiento que alimenta la
cartera/tesorería refleja las condiciones pactadas por empresa, no solo un plazo plano.
