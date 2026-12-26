# Módulo Compras

Cadena completa de aprovisionamiento: **solicitud de compra → pedido → albarán de recepción →
factura**. Cada eslabón se apoya en el anterior (casación) y la factura se contabiliza por el
puerto `IContabilizador` (respeta el modo de contabilidad de la empresa). Multiempresa (RLS).

## La cadena

1. **Solicitud de compra** (`SolicitudCompra`) — petición interna de aprovisionamiento, con su [aprobación](#solicitudes-de-compra-c7b)
   y las cantidades pedidas y pendientes de cada línea.
   Antes de pedir se puede solicitar precio a varios proveedores con una [petición de oferta](#peticiones-de-oferta-c7c) y adjudicarla.

2. **Pedido de compra** (`PedidoCompra`) — pedido a un proveedor, con toda su [cabecera](#el-pedido-completo-c1). Se puede crear
   desde una o varias solicitudes aprobadas. Estados: `Borrador → (PendienteAprobacion →) Confirmado →
   Recibido → Facturado` / `Cancelado`. Cada línea lleva **cantidad**, **cantidad recibida**,
   **cantidad facturada** y, opcionalmente, el **artículo del catálogo** (`ProductoId`) que habilita
   la entrada automática al almacén, con la **unidad en la que se pide** (`unidad`; por defecto, la de
   compra del artículo) y las unidades base que contenía al pedirla (`factorUnidad`): el precio es el de
   esa unidad y, al recibir, entran las unidades base que correspondan. El precio lleva hasta **6 decimales** (12,35 € cada mil son
   0,01235 €) y cada línea, dos **descuentos en cascada** y la **referencia del proveedor**; lo que se factura y el coste con el
   que entra en almacén van con los descuentos. Lo que no se indica lo pone el proveedor: ver
   [precio de la línea](#precio-de-la-línea-y-precios-nuevos-al-recibir-a5b). Se numera con su [serie](numeracion-series.md) (`PC` de fábrica): la
   elegida, la del proveedor, la del centro o la general. El número se toma al guardar el pedido.
3. **Albarán de compra** (`AlbaranCompra`) — la mercancía que entrega un proveedor, de uno o varios pedidos o sin pedido: ver
   [el albarán de compra](#el-albarán-de-compra-c3). Al registrarlo entra en el almacén y se anota como recibida en sus pedidos. Se numera con su
   [serie](numeracion-series.md) (`AC` de fábrica).
4. **Factura** — facturar el pedido lo **contabiliza**: crea el gasto con IVA soportado (modo Simple)
   y, en modo Completo, además el asiento de partida doble. La petición lleva:
   - `codigoIva` (opcional: un solo tipo para toda la factura) y `porcentajeIrpf` (sin él, el de la ficha del proveedor);
   - el **nº de la factura del proveedor** (`numeroFacturaProveedor`);
   - su **fecha** (`fechaFactura`, hoy si no se indica).

   El gasto guarda el número y la fecha para el libro de IVA soportado y el SII; el NIF sale de la ficha
   del proveedor.

   **Con qué IVA.** Sin `codigoIva`, si el proveedor es de un régimen especial (intracomunitario, REAGP, ISP…), el de su
   régimen; si es del general, **cada línea el IVA de compra de su artículo** y, las que no tienen artículo, el del proveedor o
   el general de la empresa (`IvaDePedido`). Se registra **una sola factura**, con una línea por cada una del pedido y el
   desglose de todos sus tipos.
   `GET /compras/pedidos/{id}/propuesta-factura?codigoIva=&porcentajeIrpf=` devuelve antes de registrar qué líneas, bases y
   cuotas saldrían, para cotejarlas con la factura del proveedor; es lo que enseña la ventana **Facturar**.

   **Qué se factura:**
   - **Con recepciones:** lo **recibido y aún sin facturar**, línea a línea. Lo que falte por llegar se
     factura en otra factura cuando se reciba.
   - **Sin ninguna recepción:** el pedido entero. Es el caso del proveedor que factura antes de servir.
     El pedido sigue admitiendo recepciones después, aunque esté `Facturado`.
   - Si todo lo recibido ya está facturado: 409 `pedido.nada_que_facturar`.

   El pedido queda `Facturado` cuando todo está facturado; mientras tanto sigue `Confirmado` o `Recibido`.
   Cada gasto queda anotado en el pedido (tabla `facturacion_pedido_compra`) y `GastoIds` los devuelve en
   orden. `HayQueFacturar` le dice a la UI si mostrar **Facturar**.

   **Anular el gasto** (`POST /gastos/{id}/anular`) **libera el pedido**: lo que facturó vuelve a estar
   pendiente de facturar. Gastos llama al puerto `IOrigenGasto`, que implementa Compras con
   `OrigenGastoCompras`.

   Los pedidos facturados antes de este cambio no guardaban qué gasto los facturó, así que no se
   enlazan: siguen `Facturado` como estaban.

## Reglas (invariantes)

- No se recibe mercancía de un pedido sin **confirmar** (409).
- Al recibir se pueden imprimir las **etiquetas** de lo que ha entrado, con su lote y su caducidad (ver `catalogo.md`, A8c).
- No se puede recibir **más de lo pedido** en una línea (400).
- No se factura dos veces la misma cantidad: cada factura cubre lo recibido y aún no facturado (o el
  pedido entero si no hay recepciones). Un pedido con algo recibido o facturado no se cancela: se cierra su pendiente.
- Todo pedido es de su empresa: verlo, cambiarlo, recibirlo o facturarlo desde otra da 404.
- El total del pedido = Σ(cantidad × precio × (1 − dto1) × (1 − dto2)) por línea, redondeada cada una al céntimo.
- Un descuento va de 0 a 100 (400 `pedido.descuento_no_valido`); con el 100, la línea es sin cargo.
- Numeración **sin huecos por serie y año**. Hasta V4d cada proveedor llevaba su cuenta y había varios pedidos «1».

## Solicitudes de compra (C7b)

`SolicitudCompra`: número de su serie (`SC2026/00001`), solicitante, fecha, **fecha necesaria**, prioridad urgente, centro de coste, almacén de
entrega, justificación y notas. Cada línea lleva un artículo del catálogo o una descripción, cantidad y unidad, **precio estimado** neto en euros,
**proveedor sugerido** (con ficha o solo su nombre) y, si es distinta, su fecha necesaria. Sin indicarlos, el proveedor es el habitual del artículo
y el precio, el que resulta de sus condiciones.

**Estados**: `Borrador → PendienteAprobacion → Aprobada`, `Rechazada` o `Anulada`. Lo que se muestra es su **situación**, que añade lo pedido: `PorPedir`,
`PedidaParcial`, `Pedida` y `Cerrada` (con lo pendiente cerrado).

- **Permiso `compra.solicitar`**: hacer solicitudes y ver las propias, sin acceso al resto de las compras. Con `compra.leer` se ven todas y con
  `compra.gestionar` se aprueban y se piden. Los centros y almacenes del formulario salen de `GET /opciones`, sin permisos sobre esos maestros.
- **Aprobación**: con una [regla](aprobaciones.md) para `SolicitudCompra`, se firma por niveles sobre el total estimado sin impuestos. Sin regla, la aprueba
  quien gestiona las compras, que recibe un aviso; la que envía quien ya gestiona las compras queda aprobada. El solicitante recibe un aviso con la decisión.
- **Rechazar y anular** exigen un motivo. Una rechazada se corrige y se vuelve a enviar. Una pendiente o aprobada sin pedidos vuelve a borrador con
  «Modificar»; con pedidos, ya no se modifica ni se anula: se **cierra** su pendiente, entero o por línea, y se puede reabrir.
- **Pedidos**: cada línea de pedido guarda la de la solicitud (`linea_solicitud_id`). Pedido no es lo solicitado menos lo que falta: se suma de los pedidos
  vigentes, así que al **cancelar** uno o cerrar su pendiente la línea vuelve a estar por pedir. Se admite pedir más de lo solicitado; no, pedir una línea ya completa.
- **Pendiente de pedir** (`GET /por-pedir`, `POST /pedidos`): las líneas pendientes de todas las solicitudes, con cantidad y proveedor ajustables. Sale **un pedido
  por proveedor y centro de coste**, en borrador o confirmado. Un proveedor bloqueado no impide los demás: el resultado indica el motivo.
- **Impreso** interno con sus importes, sus pedidos y las firmas. No usa el diseñador.

**Pantalla** (`/solicitudes-compra`): vistas «Solicitudes» y «Pendiente de pedir», filtros por situación, centro, fechas, urgentes y propias, y ficha con pestañas
Solicitud, Notas y Aprobación. «Crear pedidos» los hace sin salir de la ficha y «Nuevo pedido» abre el pedido completo con las líneas pendientes.

## Peticiones de oferta (C7c)

`PeticionOferta`: número de su serie (`PO2026/00001`), fecha, asunto, **fecha límite de las ofertas**, fecha necesaria, almacén o dirección de entrega, centro de
coste, comprador, observaciones y notas internas. Hasta 500 líneas, con artículo o sin él, cantidad, unidad, **especificaciones** y precio de referencia (lo que se
paga ahora; no se imprime), y hasta 20 proveedores, con ficha o sin ella.

- **Desde solicitudes**: con «Pedir ofertas» en una solicitud o en «Pendiente de pedir». Cada línea guarda la de su solicitud, que la hereda el pedido adjudicado.
- **Proveedores**: se proponen los que tienen condiciones de compra de los artículos o son su proveedor habitual.
- **Envío**: a cada uno la suya, en su idioma, por correo o registrando otra vía. Si se modifica después, consta como «Petición modificada» y el envío conjunto
  la vuelve a mandar solo a quien la tiene sin enviar o anterior al cambio.
- **Oferta** de cada proveedor: número, fecha, validez, plazo, divisa y cambio, forma de pago, incoterm, portes, y por línea precio, dos descuentos, cantidad mínima,
  plazo y observaciones, con hasta 60 documentos por petición (PDF o imagen, 10 MB). Puede no ofertar alguna línea o declinar, con su motivo.
- **Comparativa** en euros por unidad, con la diferencia sobre el mejor precio. Una oferta caducada no cuenta como mejor precio; se puede adjudicar, con un aviso.
  Los portes se suman para comparar ofertas completas, no en el mejor precio por línea.
- **Adjudicación**: al mejor precio por línea, a la oferta completa más económica o línea a línea, y repartiendo una cantidad entre varios. Sale un pedido por
  proveedor y centro de coste, en borrador o confirmado, con las condiciones ofertadas; si uno no se puede hacer, el resultado indica el motivo y los demás siguen.
  Opcionalmente, los precios quedan como los del proveedor para esos artículos (origen `Oferta`) hasta que acaba la validez de la oferta.
- **Situación**: `Borrador → Enviada → Respondida → AdjudicadaParcial → Adjudicada`, calculada con los pedidos vigentes: al cancelar uno, su parte vuelve a estar por
  adjudicar. Con pedidos ya no se modifica ni se anula; se cierra lo que falta, con su motivo, y se puede reabrir. Una oferta con pedidos no se cambia.
- **Impresos**: la petición usa el diseñador (`PeticionOferta`) y nunca lleva precios; la comparativa es interna.

**Pantalla** (`/peticiones-oferta`): lista con filtros por situación, fechas y texto, y ficha con pestañas Petición, Proveedores, Comparativa y Notas. El alta admite `copia`,
`solicitud` y `lineas`.

## El pedido completo (C1)

**Cabecera.** Proveedor con el NIF y el domicilio que tenía al pedir, fecha, entrega prevista, referencia del proveedor (su
presupuesto o su confirmación), a la atención de, comprador, almacén de entrada o dirección de entrega, forma de pago, Incoterm, portes, transportista,
centro de coste, divisa y cambio, observaciones (las ve el proveedor) y notas internas. `GET /compras/pedidos/nuevo?proveedorId=&fecha=` devuelve lo
que propone su ficha: Incoterm, portes, transportista, observaciones, divisa, idioma, entrega según su plazo y, como comprador, quien lo hace; con
los pedidos que ya tiene abiertos y si está bloqueado. Lo que no se indica al crearlo se toma de ahí. La forma de pago sin indicar es la de
la ficha el día de la factura.

**Líneas.** Cada una tiene su IVA, que se decide al pedir (el de compra del artículo, el del régimen del proveedor o el general) y es con el que se
factura; un tipo que no existe se rechaza en el momento. Puede llevar **otro almacén y otra fecha de entrega** que el pedido. `Totales` da la base, el
IVA, el recargo de equivalencia si la empresa está en él, y el desglose por tipo.

**Cambios** (`PUT /compras/pedidos/{id}`). Mientras quede algo por facturar se cambia todo, salvo:

| No se cambia | Código |
|---|---|
| Artículo, precio, descuentos, unidad o IVA de una línea con algo recibido o facturado, ni quitarla | `pedido.linea_recibida` |
| Su cantidad por debajo de lo recibido o facturado | `pedido.menos_que_lo_recibido` |
| La fecha a otro año (el número es del año) | `pedido.otro_anio` |
| La fecha o la divisa con algo recibido | `pedido.fecha_con_recepciones`, `pedido.divisa_con_recepciones` |
| El proveedor | se repite el pedido a otro |

Al cambiar de divisa, los precios que no se escriben se pasan a la nueva.

**Cerrar el pendiente** (`/cerrar-pendiente`, con motivo, de todo o de unas líneas): lo que no se va a recibir deja de esperarse y de contar en el
total; con todo recibido o cerrado, el pedido queda Recibido. `/reabrir` lo deshace. Un pedido facturado antes de llegar sigue
esperando sus artículos, no sus servicios.

**Envío.** `/marcar-enviado` anota cuándo, por dónde (`Email`, `Telefono`, `WhatsApp`, `Web`, `Comercial`, `Otra`) y a quién. Si después cambia algo
que ve el proveedor, `CambiadoTrasEnviar` lo dice y el pedido vuelve a la lista de los pendientes de enviar.

**Impreso.** Sale en el idioma del proveedor, con sus referencias de los artículos, la unidad en la que se pide, los dos descuentos, los impuestos, cuándo y dónde se
entrega (si las líneas van a varios almacenes, agrupadas por el suyo, con su domicilio) y el ruego de que indique el número en su albarán y en su factura. Las notas
internas no salen. Uno en borrador, pendiente de aprobación o cancelado lo dice arriba, y uno cambiado después de enviarlo dice a cuál sustituye. El diseño se puede
cambiar y asignar a un proveedor: ver [`disenos-impresos.md`](disenos-impresos.md).

**Correo.** Solo de uno confirmado (`pedido.sin_confirmar`), a los emails de pedidos de la ficha del proveedor o a los que se escriban, y queda anotado como enviado. Si
alguien lo cambia mientras se manda, sigue saliendo como cambiado. En una lista de hasta 100, el que falla no detiene a los demás y la respuesta dice por qué.

**Divisa.** La de la ficha del proveedor, con el cambio del día o el acordado (`cambioPactado`). El almacén, la contabilidad, la factura, la aprobación y los
listados van en euros. Los precios de compra nuevos solo pasan a las condiciones del proveedor si están en la misma divisa que el pedido.

**Aprobación.** El importe se mide en euros. Un pedido confirmado que al cambiarlo alcanza el umbral vuelve a `PendienteAprobacion`; con algo recibido,
la ampliación se rechaza (`pedido.ampliacion_con_aprobacion`) y va en otro pedido. Al cambiar o cancelar uno pendiente, su solicitud queda
[`Anulada`](aprobaciones.md#solicitudes-y-segregación-de-funciones) y, si hace falta, se abre otra.

**Avisos** (no impiden guardar): no llega al pedido mínimo del proveedor, ya hay otro con la misma referencia, o el cambio de la divisa tiene más de siete días.

**Lista** (`GET /compras/pedidos/lista`): fechas de pedido y de entrega, proveedor, estado, almacén, comprador, texto (número, proveedor, referencia o artículo) y
`pendientes` = `DeRecibir`, `DeFacturar`, `Retrasados` o `DeEnviar`; con lo que falta por recibir y por facturar en euros. `GET /compras/pedidos` sigue dando
la lista entera de antes.

**Interfaz** (**Compras → Pedidos de compra**, `/pedidos-compra`), a página completa como la de ventas:

- **Lista**: los filtros de arriba van en la dirección, así que se puede guardar o enviar. Señala lo retrasado, lo que falta por enviar y lo que ha cambiado
  después de enviarlo; los seleccionados se imprimen en un PDF y se envía cada uno a su proveedor. El comprador se enseña cuando hay más de uno
  (`GET /compras/pedidos/compradores`: los usuarios activos de la empresa).
- **Alta** (`/pedidos-compra/nuevo`): admite `proveedor`, `copia` (repite otro pedido, a los precios de hoy), `solicitud` (el pendiente de una aprobada) y `articulo`. Enseña lo que ya se
  le ha pedido, lo que falta para su pedido mínimo y sus **artículos habituales**, que se añaden de una vez. Sin ficha basta el nombre del proveedor.
- **Ficha** (`/pedidos-compra/{id}`): pestañas Pedido, Entrega, Recepciones y facturas, y Notas. El botón principal es lo siguiente que toca: confirmar, recibir o facturar;
  lo escrito se guarda antes. El almacén y la fecha de una línea se cambian con **Entrega**, debajo de su artículo. En **Enviar** se puede anotar un envío por otro medio.
  «Cancelar pedido» se ofrece mientras no haya llegado ni se haya facturado nada; después, «Cerrar pendiente».
- Desde **Aprobaciones** se abre el pedido de la solicitud, y desde **Solicitudes de compra**, el pedido de una aprobada.

## Facturas del buzón (C7d)

Las facturas que llegan por correo o se suben (ver [recepcion.md](recepcion.md)) se convierten aquí en facturas de compra:

- `CasacionDeRecibida` busca los albaranes y pedidos que facturan: los que citan y, si no, los que suman su importe (±0,05 €). Con varias combinaciones posibles no se elige ninguna.
- `PropuestaDeRecibida` arma la factura: líneas enlazadas con lo recibido, diferencias de cantidad y precio, cuotas, vencimientos, factura rectificada y avisos.
- `RegistrarRecibida` la registra con las mismas reglas que una factura escrita a mano, le adjunta sus archivos y deja el documento registrado; o la vincula a una que ya lo estaba.

## Conceptos adicionales del pedido (C2)

Portes, envases, seguro, aranceles, descuento de campaña… de **todo el pedido** o de **una línea**, con el mismo motor que en ventas
([`conceptos-adicionales.md`](conceptos-adicionales.md)): los mismos cálculos (importe, porcentaje, por kilo, unidad, bulto o palé), bases, repartos y orden.

| Destino | Lo factura | Total del pedido | Coste de entrada en el almacén |
|---|---|---|---|
| **Línea aparte** (`Aparte`) | el proveedor, en su línea y con su IVA | sí | solo si se marca **Repercutir en el coste de entrada** (`enCoste`) |
| **Incluido en el precio** (`EnElPrecio`) | el proveedor, dentro del precio | sí | sí |
| **Coste de terceros** (`SoloCoste`) | otro acreedor: el transitario, el transportista… | no | sí |

- **Coste de entrada.** Cada línea guarda el precio del proveedor sin conceptos (`precioSinConceptos`), el que queda (`precioUnitario`) y lo que cuesta al entrar
  (`costeUnitario`), con lo que pone cada uno (`conceptos`). La mercancía entra en el almacén a ese coste (PGC, NRV 10.ª: los gastos hasta que está en el almacén son parte del
  precio de adquisición). En pantalla, uno nuevo «en línea aparte» viene con el coste marcado mientras no haya nada recibido; en la API hay que indicarlo.
- **IVA.** En línea aparte: el que se indique; si no, el de su línea o, si es de todo el pedido, el que corresponde a ese proveedor. Los demás llevan el de su mercancía.
- **Precios del proveedor.** Los conceptos no cambian sus condiciones de compra, ni el último precio, ni las comparaciones: se usa el precio sin ellos.
- **Factura.** Los de importe fijo se facturan una vez, con la primera factura; si esa no los trae, se dejan fuera (`sinConceptos`) y van en otra. Los demás, según la mercancía
  que se factura. Cada uno va a su **cuenta** o, sin ella, a la de la mercancía. Uno excluido de la última factura del pedido se registra como gasto.
- **Cambios.** Con algo recibido o facturado no se cambian los que están en el precio o en el coste de esa mercancía (`pedido.concepto_repartido`) ni se añaden otros
  (`pedido.concepto_tardio`); los de línea aparte sin coste, sí, mientras no estén facturados. Al quitar una línea se quitan los suyos.
- **Provisión por albaranes.** El asiento de la recepción es solo de la mercancía; los conceptos se contabilizan con la factura.
- Suplidos: en la factura de compra, no en el pedido (`cargo.suplido_compra`).
- **Automáticos y guardados.** Los que se añaden siempre a todos los proveedores, a un tipo o a uno (a todo el documento, o a las líneas de un artículo o de una familia), y los que se guardan para elegirlos, en **Compras › Conceptos adicionales**
  ([detalle](conceptos-adicionales.md#en-compras-c2)).
- **Conceptos por acreedor** (`/informes/cargos-acreedor`): los costes de terceros salen a nombre de quien los factura al recibir la mercancía, junto con los de las ventas.
- **Impreso.** Salen los que factura el proveedor, bajo su línea o al pie; los de terceros, la cuenta y el coste, no.

`POST /compras/conceptos/calcular` da lo que sumaría un pedido sin guardarlo: precio, coste de cada línea, importe de cada concepto y totales.

## El albarán de compra (C3)

Se registra desde un pedido (`/compras/pedidos/{id}/recibir`, `PedidoId`) o por sí mismo (`POST /compras/albaranes`), con líneas de **varios pedidos** del mismo
proveedor y líneas **sin pedido**. Cada línea del pedido trae lo suyo (artículo, precio, descuentos, IVA, referencia, conceptos), que se puede cambiar; una sin pedido
sale con las condiciones del proveedor, como la de un pedido.

- **Cabecera.** Proveedor y su NIF, que quedan fijados, su número de albarán (`Referencia`; si ya hay otro con el mismo, se avisa), fecha, almacén, forma de pago,
  incoterm, portes, transportista del maestro, matrícula, conductor, salida y llegada, bultos, peso, centro de coste, observaciones y notas internas. De varios pedidos
  se toma el dato en el que coinciden todos; si difieren la forma de pago o el centro, se avisa. La `FechaSalida` de lo comprado en otro país de la UE decide en qué
  periodo tributa su [envase de plástico](modelo-592.md).
- **Estados.** `PendienteValorar` (hay líneas sin precio) → `PendienteFacturar` → `FacturadoParcial` → `Facturado`; o bien `SinFactura` (cerrado con un motivo; se puede
  reabrir), `Devuelto` (devuelto por completo sin facturar) y `Anulado`.
- **Importaciones.** Los aranceles y el IVA no deducible de una [declaración de importación](importaciones.md) se imputan al coste de los albaranes de su mercancía.
- **Devoluciones.** La mercancía se devuelve al proveedor con su [propio documento](devoluciones-compra.md). El albarán muestra lo devuelto de cada línea; con devoluciones no se anula ni cambia
  su mercancía.
- **Almacén.** Cada artículo entra en el almacén de su línea o en el del albarán, con su lote, al coste de la compra: precio con sus descuentos, conceptos en el precio y
  parte de los que van al coste, en euros. Sin precio, entra a un coste estimado, que se corrige al valorarlo o al facturarlo. Las facturas
  [lo corrigen](#coste-de-entrada-y-facturas-c4d).
- **De más.** No se recibe más de lo pedido, salvo hasta el porcentaje de `compras.exceso_recepcion` (0 de fábrica), y se avisa. Se factura todo lo recibido.
- **Cambios** mientras no esté facturado ni cerrado: datos, precios, cantidades, lotes y líneas. Al cambiar la mercancía se rehacen su entrada y lo recibido en los pedidos;
  al cambiar el precio, el coste de la entrada. Si parte ya ha salido del almacén, la cantidad no se puede bajar.
- **Anular** (con motivo) saca la mercancía del almacén, la devuelve a lo pendiente de recibir y deshace el asiento. El número no se reutiliza.
- **Factura.** Una factura reúne líneas de varios albaranes y pedidos (`/compras/facturas`, ver [Gastos](gastos.md)). «Facturar» en el pedido registra la suya de una vez, al precio del albarán (`facturacion_albaran_compra` guarda cuánto y con qué gasto). Si la factura llegó antes
  que la mercancía, el albarán nace facturado (`anticipada`). Al anular el gasto queda otra vez pendiente.
- **Asiento.** Con «contabilizar albaranes», la provisión de lo recibido sin facturar (4009): se rehace al cambiarlo y se cancela al facturarlo, cerrarlo o anularlo.
- **Conceptos adicionales.** Los de sus pedidos que afectan al precio o al coste vienen con la línea; el albarán puede añadir los suyos, por línea o del documento.
- **Periodo cerrado.** No se registra, cambia de mercancía, fecha o almacén, ni se anula. Precio y datos, sí.
- **Moneda.** La de sus pedidos y su cambio; no se mezclan monedas en un albarán.
- **Impreso.** Es un documento interno: sale en español, con sus líneas agrupadas por pedido, sus lotes y caducidades, el almacén de cada una y sitio para la firma de quien
  recibe. `valorado=false` quita precios y totales, para el almacén. Uno anulado o cerrado sin factura lo dice arriba, con su motivo. Se puede cambiar el diseño y asignarlo a
  un proveedor o a una serie: ver [`disenos-impresos.md`](disenos-impresos.md).

**Transporte internacional** (C6b). El albarán admite en `internacional` los datos con que la mercancía cruza la frontera, para el despacho y la declaración Intrastat: modalidad de
transporte (`modo`, códigos 1 a 9), contenedor o contenedores, precinto, buque o vuelo (`medio`), conocimiento de embarque, AWB o CMR (`conocimiento`), lugares de carga y descarga, país de
expedición (sin indicar, el del proveedor) y naturaleza de la transacción (sin indicar, `11`, compraventa). El dígito de control de los contenedores se comprueba (ISO 6346): si no corresponde
se avisa, pero se guarda. Cada línea puede llevar su `paisOrigen`; sin indicar, el del artículo. Todo ello sale en el impreso, se puede usar en un diseño propio y el contenedor y el
conocimiento se encuentran desde la lista. Errores: `albaran.modo_transporte`, `albaran.naturaleza`, `albaran.pais`, `albaran.texto_largo` (400).

**Interfaz** (**Compras → Albaranes de compra**, `/albaranes-compra`):
- **Lista**: estado, almacén, fechas y texto; los seleccionados se imprimen juntos.
- **Alta** (`/albaranes-compra/nuevo`): admite `proveedor`, `pedidos` (uno o varios, separados por comas) y `articulo`. «Recuperar de pedidos» añade lo que el proveedor tiene por
  servir, eligiendo líneas y cantidades; el lector de códigos suma en la línea que lo espera, con su lote y su caducidad. También se abre desde la ficha del pedido y, con varios
  seleccionados del mismo proveedor, desde su lista. «Recibir», en el pedido, sigue siendo el camino corto para uno solo.
- **Ficha** (`/albaranes-compra/{id}`): pestañas Albarán, Transporte (con el internacional si el proveedor es de otro país o se añade), Coste de entrada (previsto, ajustes de cada factura y resultado), Facturas y Notas, con anular, cerrar sin factura, reabrir, etiquetas e imprimir. Con algo facturado solo se
  cambian los precios de lo que falta.
- Los precios recibidos pasan a la ficha del proveedor según el ajuste de la empresa (`compras.precio_proveedor_al_recibir`); cada albarán puede decir otra cosa.

| Método | Ruta | Permiso | Descripción |
|---|---|---|---|
| `GET` | `/compras/albaranes` | `compra.leer` | La lista, filtrada: `desde`, `hasta`, `proveedorId`, `estado`, `almacenId`, `porFacturar` y `texto` (número, el del proveedor, su nombre, un pedido, un artículo, un lote, el contenedor o el conocimiento de embarque). |
| `GET` | `/compras/albaranes/nuevo` | `compra.leer` | Lo que propone un proveedor y sus pedidos por recibir (`proveedorId`, `fecha`). |
| `POST` | `/compras/albaranes/calcular` | `compra.leer` | Precios, coste, impuestos y totales sin guardarlo. |
| `GET` | `/compras/albaranes/{id}` | `compra.leer` | La ficha. |
| `POST` | `/compras/albaranes` | `compra.gestionar` | Lo registra. **201** |
| `PUT` | `/compras/albaranes/{id}` | `compra.gestionar` | Lo cambia: la cabecera tal como queda y las líneas (`id`); las que no vienen se quitan. Sin `lineas`, se dejan como están. |
| `POST` | `/compras/albaranes/{id}/cerrar` | `compra.gestionar` | Lo cierra sin factura (`motivo`). |
| `POST` | `/compras/albaranes/{id}/reabrir` | `compra.gestionar` | Vuelve a quedar pendiente de facturar. |
| `POST` | `/compras/albaranes/{id}/anular` | `compra.gestionar` | Lo anula (`motivo`). |
| `GET` | `/compras/albaranes/{id}/pdf` | `compra.leer` | El impreso: `valorado` (sí, si no se dice), `idioma` y `diseno`. |
| `POST` | `/compras/albaranes/impresion` | `compra.leer` | Hasta 300 en un solo PDF (`ids`, `valorado`, `diseno`). |

## Coste de entrada y facturas (C4d)

La mercancía entra al coste **previsto** (precio, conceptos y su cambio). Cada factura de compra registrada que la afecta lo corrige, y con él la valoración del almacén y el
coste de lo que ya haya salido. Los ajustes (`albaran_compra.ajustes_coste`) van por línea y en euros:

| Origen | Qué cambia el coste |
|---|---|
| `Precio` | El precio facturado no es el del albarán, o el cambio de la moneda es otro. Una diferencia de un céntimo es redondeo. |
| `Impuesto` | El IVA que no se puede deducir: parte no deducible de la línea, o empresa en recargo de equivalencia. |
| `Concepto` | Un concepto adicional del proveedor que va al coste se factura por otro importe. |
| `Acreedor` | El transportista, el transitario… factura por otro importe un concepto de compra ([liquidación](conceptos-adicionales.md#liquidación-con-la-factura-del-acreedor-c4d)). |
| `Imputacion` | Un gasto que no estaba previsto se imputa a los albaranes: por importe, kilos, unidades o bultos, y dentro de cada uno entre sus artículos. El reparto cuadra al céntimo. |

- Se recalculan enteros cada vez: al registrar, corregir, aprobar, anular o rechazar una factura, y al cambiar el albarán. Una factura **pendiente de aprobación** no cuenta hasta que se aprueba.
- Una factura **rectificativa** por precio, calidad, descuento posterior o error de IVA corrige esos ajustes línea a línea, con su propio número. Lo que se devuelve o no llegó no cambia lo que cuesta el resto.
- El peso de cada albarán en una imputación se guarda al registrar la factura. El coste de una línea nunca baja de cero.
- Se corrige también en un periodo cerrado: cambia el valor del almacén, no el albarán. El asiento de la recepción (4009) no cambia: la diferencia la recoge el de la factura.
- **Sin precio.** Al facturar una línea recibida sin precio, el albarán se valora con el de la factura (la media, si viene en varias líneas): coste, asiento de la recepción y precios del
  proveedor. Anular la factura no se lo quita.
- El margen de las ventas usa el coste del almacén; los conceptos previstos de un pedido que la factura no trae siguen en él.

## Precio de la línea y precios nuevos al recibir (A5b)

**Al pedir.** Una línea con artículo toma de las [condiciones del proveedor](catalogo.md#multiproveedor) lo que no se le indique:
la unidad en la que lo sirve, el precio del tramo que alcanza la cantidad el día del pedido, sus dos descuentos y su referencia. Si
no tiene precio ese día (o lo tiene en una divisa sin tipo de cambio), el de compra de la ficha. Un precio escrito manda, y entonces
los descuentos de la tarifa no se le suman. Los precios en otra divisa se pasan a la del pedido.

La pantalla del pedido pregunta esa propuesta (`GET /compras/precio`) cada vez que cambia el proveedor, el artículo, la
cantidad, la unidad o la fecha, y no toca lo que ya se ha escrito a mano. Avisa si no se llega al mínimo del proveedor o no es uno
de sus múltiplos, y ofrece pedir la cantidad que sí sirve.

**Al recibir** (`PreciosAlRecibirPedido`), en las condiciones del proveedor:

- queda anotada la **última compra** (fecha, cantidad, precio y albarán), aunque el precio no cambie;
- si el precio del pedido no es el que tenía el proveedor **el día del pedido**, el nuevo pasa a ser el suyo desde ese día, con el
  albarán como origen, y el anterior queda en el histórico. Si no tenía condiciones en ese artículo, se le crean;
- no se cambia si su precio está en otra divisa que la del pedido ni si la línea fue sin cargo.

La recepción enseña los precios que cambian (`GET /compras/pedidos/{id}/cambios-precio`) y se puede marcar que no se guarden
(`actualizarPrecios: false`). Si no se dice, deciden los ajustes de la empresa (**Ajustes → Parámetros → Compras**):

| Ajuste | Por defecto | Qué hace |
|---|---|---|
| `compras.precio_proveedor_al_recibir` | sí | El precio nuevo pasa a ser el del proveedor. |
| `compras.coste_ficha_al_recibir` | no | El precio de compra de la ficha del artículo pasa a ser el de lo recibido, si es del proveedor habitual o no hay habitual. |

## Informes de compras (C8)

**Documentos de compra pendientes** (`/pendientes-compra`, en Compras › Análisis) reúne lo que espera algo, con sus totales por
grupo, el impreso (completo o resumen) y la hoja de cálculo:

- **Pedidos por recibir**, línea a línea: fecha prevista de la línea o, si no tiene, la del pedido; días de retraso; lo pedido, lo recibido y
  lo pendiente; lo facturado sin recibir; si se ha enviado al proveedor tal como está ahora; y cuándo se reclamó. Por proveedor, comprador,
  fecha, semana o mes previstos, artículo, familia, almacén o pedido. Lo cerrado o cancelado no se espera; un pedido facturado antes de
  llegar la mercancía, sí.
- **Albaranes por facturar**: lo que falta de cada uno, los que están sin valorar y los que han pasado el plazo del proveedor para emitir la
  factura (el día 15 del mes siguiente, art. 11 del RD 1619/2012). Si la empresa contabiliza los albaranes, el **cotejo con la 4009** compara
  el saldo de la cuenta con lo pendiente de los albaranes contabilizados: la diferencia son asientos manuales o anteriores (puerto
  `ICotejoContable`, lo implementa Contabilidad).
- **Devoluciones** pendientes de salida, de abono o de reposición.

Con los documentos seleccionados se registra la recepción, la factura o el abono (de un solo proveedor), se imprimen o se envían juntos y se
**reclama la entrega**: un correo por pedido, en el idioma del proveedor, con las líneas pendientes, su fecha prevista y el pedido adjunto. En el
pedido queda la fecha de la última reclamación. También está en la ficha del pedido.

**Adjuntos** (C9). El pedido, el albarán y la devolución tienen la pestaña «Adjuntos»: el albarán firmado del proveedor, las fotos de una incidencia, un
certificado… PDF, imagen o XML de hasta 10 MB, 20 por documento. Se admiten también en un documento anulado o de un periodo cerrado, y en un albarán
nuevo se eligen antes de registrarlo. API: `GET` `POST` `/compras/{pedidos|albaranes|devoluciones}/{id}/adjuntos` y `GET` `DELETE` `…/{adjuntoId}`.

**Análisis de compras** (`/analisis-compras`) usa el [motor de análisis](informes.md#análisis-de-datos-v5b) con cuatro orígenes: facturas de compra
y gastos, albaranes, pedidos y devoluciones a proveedores, y 31 informes predefinidos: por proveedor, artículo, familia, marca, provincia o
mercado; evolución y variación sobre el año anterior; ABC; precio medio, mínimo, máximo, primero y último de cada artículo y su evolución
mensual; cumplimiento y plazo de entrega de cada proveedor; coste de entrada; y devoluciones por causa. Criterios:

- **Qué es una compra**: las facturas registradas, sin las anuladas ni las pendientes de aprobación. Una rectificativa por sustitución resta la
  original; una que solo cambia el precio (descuento, precio, calidad o tipo de IVA) no cambia las unidades. Los suplidos no son compras. Los
  derechos de importación de un DUA entran como «Derechos de importación».
- **Importes en euros** al cambio del documento y **cantidades en la unidad de existencias** del artículo, para comparar cajas con unidades.
- **Cumplimiento** y plazos se ponderan por el importe de cada línea.

## API

**Solicitudes** (`/compras/solicitudes`)

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/compras/solicitudes` | `compra.leer` · `compra.solicitar` | Las visibles para el usuario, con sus líneas (interfaz clásica). |
| `GET` | `/compras/solicitudes/lista` | `compra.leer` · `compra.solicitar` | Con `desde`, `hasta`, `situacion`, `centroCosteId`, `texto`, `pendientes`, `urgentes` y `mias`. Hasta 500. |
| `GET` | `/compras/solicitudes/{id}` · `/{id}/pdf` | `compra.leer` · `compra.solicitar` | Una, con los pedidos de cada línea, y su impreso. |
| `GET` | `/compras/solicitudes/opciones` | `compra.solicitar` · `compra.leer` | Centros de coste y almacenes activos. |
| `GET` | `/compras/solicitudes/por-pedir` | `compra.leer` | Las líneas aprobadas pendientes de pedir. |
| `POST` | `/compras/solicitudes` | `compra.solicitar` · `compra.gestionar` | La crea y, con `enviar`, la envía. **201** |
| `PUT` | `/compras/solicitudes/{id}` | `compra.solicitar` · `compra.gestionar` | Cambia una en borrador o rechazada, entera. |
| `POST` | `/{id}/enviar` · `/borrador` · `/anular` · `/cerrar` · `/reabrir` | `compra.solicitar` · `compra.gestionar` | `anular` y `cerrar` con `motivo`; `cerrar` y `reabrir`, con `lineaIds` si no es entera. |
| `POST` | `/{id}/aprobar` · `/rechazar` | `compra.gestionar` | Sin regla de aprobación; con ella, 409 `solicitud.requiere_firma`. |
| `POST` | `/compras/solicitudes/pedidos` | `compra.gestionar` | `{lineas:[{lineaId, cantidad?, proveedorId?, proveedorTexto?}], confirmar}`: un resultado por proveedor. |

**Peticiones de oferta** (`/compras/peticiones-oferta`). Leer pide `compra.leer`; lo demás, `compra.gestionar`.

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/lista` | Con `desde`, `hasta`, `situacion`, `proveedorId`, `texto` y `pendientes`. Hasta 500. |
| `GET` | `/proveedores?articulo=…` | Los que sirven esos artículos, primero los habituales. |
| `GET` | `/{id}` · `/{id}/pdf` · `/{id}/comparativa` | Una entera, su impreso (`proveedor`, `idioma`, `diseno`) y la comparativa. |
| `POST` | `/` | La crea. **201** |
| `PUT` | `/{id}` | La cambia entera, con las ofertas que ya tiene. 409 con pedidos. |
| `POST` | `/{id}/enviar` · `/{id}/marcar-enviada` | A los `ofertaIds` indicados o a los pendientes de envío; el primero devuelve a quién ha llegado y, si no, por qué. |
| `POST` | `/{id}/adjudicar` | `{lineas:[{lineaId, ofertaId, cantidad?}], confirmar, guardarPrecios}`: un resultado por pedido. |
| `POST` | `/{id}/cerrar` · `/anular` · `/reabrir` | Los dos primeros, con `motivo`. |
| `PUT` `DELETE` | `/{id}/proveedores/{ofertaId}/oferta` | Registra o borra la respuesta de un proveedor. |
| `POST` | `/{id}/proveedores/{ofertaId}/enviar` · `/declinar` · `/adjuntos` | Envío a uno, sin oferta (con `motivo`) y documentos. |
| `GET` `DELETE` | `/{id}/adjuntos/{adjuntoId}` | Descarga o elimina un documento. |

**Pedidos** (`/compras/pedidos`)

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/compras/pedidos` | `compra.leer` | Lista pedidos. |
| `GET` | `/compras/pedidos/lista` | `compra.leer` | Lista con filtros y lo pendiente de cada uno. |
| `GET` | `/compras/pedidos/nuevo` | `compra.leer` | Lo que propone la ficha del proveedor (`proveedorId`, `fecha`) y sus pedidos abiertos. |
| `GET` | `/compras/pedidos/compradores` | `compra.leer` | Los usuarios activos de la empresa, para elegir el comprador. |
| `GET` | `/compras/pedidos/{id}` | `compra.leer` | Obtiene un pedido. |
| `PUT` | `/compras/pedidos/{id}` | `compra.gestionar` | Lo cambia: cabecera y líneas. Lo que no se envía queda como está. |
| `POST` | `/compras/pedidos/{id}/cerrar-pendiente` | `compra.gestionar` | Cierra lo que no se va a recibir (`lineaIds`, `motivo`). |
| `POST` | `/compras/pedidos/{id}/reabrir` | `compra.gestionar` | Vuelve a esperar lo cerrado (`lineaIds`). |
| `POST` `DELETE` | `/compras/pedidos/{id}/marcar-enviado` | `compra.gestionar` | Anota o quita el envío al proveedor (`via`, `destinatario`). |
| `GET` | `/compras/pedidos/{id}/pdf` | `compra.leer` | El impreso (`idioma`, `diseno`). |
| `POST` | `/compras/pedidos/impresion` | `compra.leer` | Varios en un PDF (`ids`, hasta 300; `diseno`). |
| `GET` | `/compras/pedidos/{id}/destinatarios` | `compra.leer` | A quién se enviaría. |
| `POST` | `/compras/pedidos/{id}/enviar` | `compra.gestionar` | Lo manda por correo y lo anota (`email` opcional). |
| `POST` | `/compras/pedidos/{id}/reclamar` | `compra.gestionar` | Reclama por correo lo pendiente de recibir y anota la fecha (`email` opcional). 409 si no hay nada pendiente. |
| `POST` | `/compras/pedidos/enviar` | `compra.gestionar` | Manda varios (`ids`, hasta 100): a quién ha ido cada uno o por qué no. |
| `GET` | `/compras/pedidos/{id}/albaranes` | `compra.leer` | Albaranes del pedido. |
| `GET` | `/compras/precio` | `compra.leer` | A cuánto se pide un artículo: `productoId` y, opcionales, `proveedorId`, `unidad`, `cantidad`, `fecha`, `divisa` y `cambio`. |
| `POST` | `/compras/pedidos` | `compra.gestionar` | Crea un pedido (cada línea admite `lineaSolicitudId`) y, con `confirmar`, lo confirma. **201** |
| `GET` | `/compras/pedidos/{id}/cambios-precio` | `compra.leer` | Precios por recibir que no son los que tenía el proveedor. |
| `POST` | `/compras/pedidos/{id}/confirmar` | `compra.gestionar` | Confirma. |
| `GET` | `/compras/pedidos/{id}/por-recibir` | `compra.leer` | Lo pendiente de recibir y cómo se llevan los lotes de cada artículo. |
| `POST` | `/compras/pedidos/{id}/recibir` | `compra.gestionar` | Registra un albarán de recepción, con los lotes o números de serie de cada línea; `avisos` dice lo que no ha entrado en el almacén y por qué. **201** |
| `GET` | `/compras/pedidos/{id}/propuesta-factura` | `compra.leer` | Lo que se registraría al facturar ahora, por tipo de IVA (`sinConceptos`: los que no trae la factura). |
| `POST` | `/compras/conceptos/calcular` | `compra.leer` | Lo que suman los conceptos adicionales de un pedido sin guardarlo. |
| `GET` | `/compras/conceptos/proveedor/{id}` | `compra.leer` | Los que la empresa añade siempre a sus pedidos, en la moneda que se indique (`divisa`, `cambio`). Con el id a cero, los de un proveedor sin ficha. |
| `GET` | `/compras/conceptos/proveedor/{id}/articulos` | `compra.leer` | Los que añade en las líneas de esos artículos (`articulo`, repetido), por artículo. |
| `GET` | `/compras/conceptos/guardados` | `compra.leer` | Los guardados «Solo a petición». |
| `GET` `POST` `PUT` `DELETE` | `/parametros/conceptos-compra` | `empresa.ajustes` | El maestro. `PUT /{id}/activo` lo activa o lo desactiva. |
| `POST` | `/compras/pedidos/{id}/facturar` | `compra.gestionar` | Factura lo recibido sin facturar, o el pedido entero si no hay recepciones (genera gasto / asiento). |
| `POST` | `/compras/pedidos/{id}/cancelar` | `compra.gestionar` | Cancela. |

**Reposición** (`/compras/reposicion`)

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/compras/reposicion` | `compra.leer` | Todo lo que hay que reponer, por almacén o en toda la empresa, con el proveedor propuesto (`criterio=Habitual\|Precio\|Plazo`), lo que cuesta pedírselo a los demás y de qué almacén se puede traer. |
| `POST` | `/compras/reposicion/generar` | `compra.gestionar` | Crea un pedido de compra (borrador) por proveedor y almacén de entrega. |
| `GET` | `/compras/reposicion/niveles` | `inventario.leer` | Informe de niveles: cada artículo con niveles, por almacén y en toda la empresa, y cómo está. |

Hay **un solo cálculo** (`CalcularReposicion`, y en el dominio `PropuestaReposicion` y `PlanReposicion`) para lo que falta para servir y lo que
ha llegado a sus niveles de stock. Antes eran dos listas que no se conocían y podían pedir lo mismo dos veces. Para cada artículo:

- **Previsto** = lo que hay y se puede servir + lo pedido a proveedores sin recibir + lo que viene en un traspaso + lo que se está fabricando − lo comprometido: pedidos de
  venta pendientes de servir (`IDemandaVentas`), componentes de las órdenes de fabricación abiertas (`IDemandaProduccion`) y reservas a mano. Los
  lotes que hoy no se pueden servir (`IStockParaReponer`) no cuentan.
- **Condición**: si el previsto es negativo (**falta para servir**), o si llega al **umbral**, que es el mayor entre el mínimo y el punto de pedido.
  Este es el puesto a mano o, si no lo hay, `consumo diario × plazo + seguridad`, con el consumo de los últimos 90 días (en un almacén, también lo
  que otros se llevan de él). Sin plazo en el nivel ni en la ficha vale el del proveedor.
- **Cantidad**: hasta el máximo o, sin él, hasta el umbral, en los múltiplos del nivel.
- **Ámbito**: primero cada almacén con [niveles propios](inventario.md#niveles-de-stock-por-almacén-y-temporada) y después toda la empresa. El que da a
  otro cuenta lo que le van a pedir; lo que ya se propone comprar para un almacén cuenta en el total.
- **Origen**: comprando, o con un traspaso si el nivel lo dice (hasta donde llegue lo que el origen tiene libre).
- Lo que está en **pedidos en borrador** o en **traspasos sin enviar** se avisa y se descuenta de lo que se pide; si ya está todo, no se vuelve a pedir solo.
- Los artículos sin control de existencias o de baja salen solo por lo que falte para servir; un servicio, si se compra a un proveedor.

**Proveedor propuesto.** Lo decide el criterio: el proveedor **habitual** (por defecto: el del nivel de stock o, si no dice, el del
artículo; si no lo hay o no se le puede pedir, el más barato), el **más barato** o el que **antes lo sirve**. De cada proveedor se da lo que habría
que pedirle, en su unidad y con su mínimo y sus múltiplos, y el precio de esa cantidad. No se propone a los que están de baja o bloqueados para
pedidos de compra (`ProveedoresParaPedir`); si es el que tocaba, se dice por qué.

`generar` admite, por artículo y almacén, otro proveedor y otra cantidad (`encargos`) y crea los pedidos con `CrearPedido`, que pone los precios.
Un proveedor sin condiciones se puede elegir: se le pide como dice la ficha. Lo que no tiene proveedor vuelve en `sinProveedor`, y si el pedido de
un proveedor no se puede crear, los demás sí, y su motivo vuelve en `errores`.

En la interfaz es **Compras → Reposición** (también en Almacén): cada fila dice por qué falta y se elige cómo reponerla, comprando, trayéndola de
otro almacén o fabricándola si tiene escandallo. Los pedidos, los traspasos y las órdenes de fabricación se crean con botones separados;
los traspasos quedan en borrador, uno por cada pareja de almacenes, y se [envían](inventario.md#traspasos-con-documento-al4) al cargarlos.
**Almacén → Niveles de stock** es el informe: bajo mínimo, por reponer, sobre máximo o bien, con lo que falta, lo que sobra y lo que vale; se filtra, se
exporta y se imprime como se ve.

**Asignación al recibir (cierre del circuito):** cuando se **recibe** un pedido de compra indicando
almacén, además de dar entrada al stock, el stock recién entrado se **reserva a los pedidos de venta** que
lo esperaban (puerto `IAsignacionVentas`, lo implementa Facturación). Recorre los pedidos vivos con
demanda del artículo de **más antiguo a más reciente** y reserva lo que a cada uno le falte por cubrir
(pendiente de servir − ya reservado), hasta agotar el disponible. Así el ciclo queda trazado:
venta → necesidad → encargo → recepción → reserva de vuelta al pedido de venta.

## Composición

- Resuelve el proveedor en **Terceros** (`IConsultaProveedores`) al crear un pedido con `ProveedorId`.
- La reposición lee la demanda y el stock de otros módulos por **puertos en el núcleo**
  (`IDemandaVentas`, `IDemandaProduccion`, `IStockParaReponer`) y la ficha del artículo por `IConsultaProductos` (Catálogo).
- La factura del pedido se contabiliza por el puerto **`IContabilizador`** de Recepción/Contabilidad,
  así que respeta el **modo de contabilidad** (Simple = gasto; Completo = gasto + asiento). No es
  una transacción única entre módulos (mejora futura).

## Persistencia

- Esquema **`compras`**: `solicitud_compra`, `pedido_compra`, `albaran_compra` (con sus líneas como
  colecciones propias). RLS por empresa en las tres tablas padre.
- `pedido_compra` lleva `ejercicio` y `numero` (índice único por empresa·ejercicio·proveedor·número);
  `albaran_compra` lleva `numero`; las líneas de pedido y albarán llevan `producto_id` (opcional).
- La entrada automática usa el puerto `IEntradaInventarioCompras` (aplicación), implementado en la
  infraestructura sobre el módulo **Inventario** (resuelve la ubicación por defecto y registra la
  entrada). Mantiene el proyecto de aplicación de Compras sin dependencia de Inventario.
- `facturacion_pedido_compra` (dependiente del pedido): una fila por línea y gasto, con `orden`,
  `gasto_id`, `linea_pedido_id` y `cantidad`. Lleva el índice `ix_facturacion_pedido_compra_gasto` para
  encontrar el pedido de un gasto al anularlo.
- Migraciones:
  - `MigracionInicialCompras`: incluye la activación de RLS.
  - `NumeracionYProductoCompras`: numeración por serie y `producto_id`.
  - `FacturacionPorRecepciones`: la tabla de facturaciones, sin relleno de datos antiguos.
  - `PedidoDeCompraCompleto` (C1): cabecera, divisa, envío, cierre del pendiente y almacén, fecha e IVA por línea.
  - `AlbaranDeCompraCompleto` (C3): el albarán deja de colgar de un pedido (cada línea lleva el suyo) y tiene proveedor, moneda, precios, IVA, estado, conceptos y lo facturado. A los
    que había se les da lo de su pedido; los de pedidos cancelados quedan «Sin factura». Volver atrás elimina los anulados y lo que no tiene pedido; uno de varios queda en el primero.
  - `AjustesDeCoste` (C4d): lo que cambian las facturas el coste de cada línea del albarán.
  - `ConceptosDePedidoDeCompra` (C2): `concepto_pedido_compra`; lo que pone cada concepto por unidad y las medidas, en la línea; y la facturación de un concepto, que no lleva línea.

  - `SolicitudesDeCompra` (C7b): cabecera, numeración y decisión de la solicitud; precio, proveedor y cierre por línea; y `linea_solicitud_id` en las líneas de pedido. Las que
    había se numeran por fecha con la serie `SC`; las convertidas se enlazan con las líneas de su pedido por descripción o por posición.
  - `PeticionesDeOferta` (C7c): `peticion_oferta`, sus líneas, las ofertas con sus precios y sus adjuntos, y en las líneas de pedido la petición y la oferta de las que salen.
  - `AdjuntosDeCompra` (C9): `adjunto_compra`, con RLS: los documentos adjuntos de pedidos, albaranes y devoluciones.

## Tests

- **Unitarios**:
  - totales del pedido;
  - recepción: no sin confirmar, parcial o total, sin recibir de más;
  - facturación: sin recepciones se factura todo y no dos veces; con recepciones solo lo recibido, y el
    resto queda pendiente; un pedido facturado antes de llegar la mercancía admite la recepción;
  - `SolicitudCompraTests` (C7b): estados, situación según lo pedido, cierre y reapertura;
  - `PeticionOfertaTests` (C7c): ofertas, mejor precio, adjudicación por partes y situación;
  - `EdicionPedidoCompraTests` (C1): cambiar líneas y fecha, cerrar y reabrir, enviado, divisa y límites.
- **Integración**: la **cadena completa** solicitud → aprobar → pedido (desde la solicitud, que queda
  Pedida) → confirmar → recibir (albarán total) → facturar, comprobando que genera el gasto que
  cuadra (40 base + 21 % = 48,40); que no se recibe un pedido sin confirmar (409); la **numeración seguida**
  de los pedidos, sean del proveedor que sean; y la **entrada automática** al recibir con
  almacén, que cae en la ubicación por defecto del proveedor (no en la general).
  `PedidoCompraCompletoEndpointsTests` (C1) recorre el pedido entero: propuesta del proveedor, IVA por línea, cambios, cierre, varios
  almacenes, dólares, envío, lista y aprobación.
  `PeticionesOfertaEndpointsTests` (C7c): de la solicitud a los pedidos adjudicados, envío por correo, ofertas en otra divisa, precios guardados y adjuntos.
  `ConceptosPedidoCompraEndpointsTests` (C2): del pedido al coste de entrada y a las facturas, el asiento, el cálculo previo, los cambios, el IVA, otra moneda y el impreso.
  `AlbaranCompraEndpointsTests` (C3): varios pedidos, sin pedido, sin precio, corregir, facturar y liberar, factura anterior, anular, cerrar, recibir de más, periodo cerrado, otra moneda y acreedor.
  `CosteDeEntradaEndpointsTests` (C4d): precio, cambio, IVA no deducible, conceptos, acreedores e imputaciones, con el almacén, al corregir y al anular; aprobación; y lo recibido sin precio.
  Unitarios, `AjustesDeCosteTests`.
  `ImpresoPedidoCompraTests` (C1) lee el PDF real y el correo: idioma, varios almacenes, varios a la vez, el servidor que falla y el diseño de un proveedor.
  `SolicitudesCompraEndpointsTests` (C7b): quién ve y hace qué, aprobación con y sin regla, varios pedidos de varias solicitudes, cancelación, cierre, impreso y validaciones.
  `AdjuntosCompraEndpointsTests` (C9): los adjuntos de cada clase de documento, el máximo, los formatos y la separación por empresa.
  `ComprasPendientesEndpointsTests` y `AnalisisComprasEndpointsTests` (C8): lo pendiente de cada clase con su cotejo, la reclamación, los impresos y las cifras de cada origen del análisis.
  `FacturacionPorEntregasTests` comprueba que se factura solo lo recibido (base 12 de 18) y que anular el
  gasto deja el pedido otra vez pendiente de facturar.

## Futuro (documentado)

