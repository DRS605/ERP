# Ciclo de venta (presupuesto, pedido y albarán)

Completa el lado de ventas al nivel del de compras: **presupuesto → pedido de venta → albarán de
entrega → factura**. Vive en el módulo **Facturación** y reutiliza toda la maquinaria de emisión de
facturas (numeración correlativa, VeriFactu, salida de existencias, vencimientos y contabilización).
Multiempresa (RLS sobre `presupuesto`, `pedido_venta` y `albaran_venta`).

## Presupuesto (V2b)

Primer eslabón: lo que se le ofrece a un cliente y hasta cuándo vale. **No es un documento fiscal**: ni numeración correlativa legal ni VeriFactu. También se le hace a un
cliente **potencial**, que no admite pedidos, albaranes ni facturas.

**Ventas › Presupuestos** (`/presupuestos`) los lista con lo que ha contestado cada cliente, en qué ha acabado cada uno («Pedido PV…», «Factura…») y cuáles caducan en los
próximos 7 días. Se busca por estado, fechas, hasta cuándo valen y texto. Cada uno se abre a página completa.

- **Cabecera.** Fecha, **vale hasta**, su referencia, **a la atención de** (una persona de contacto del cliente), **plazo de entrega** con palabras, almacén, comercial, forma de
  pago, centro de coste, dirección de envío, transportista, portes, Incoterm, observaciones (se imprimen) y notas internas (no). Todo pasa al pedido, al albarán o a la factura
  que salga de él.
- **Al empezarlo** (`GET /presupuestos/nuevo?clienteId=`) trae lo habitual del cliente, los días que valen los presupuestos de la empresa (ajuste
  `ventas.dias_validez_presupuesto`, 30) y los que el cliente tiene **sin contestar**. **Copiar** abre uno nuevo con lo mismo y los precios de hoy.
- **Precios.** Los del cliente el día del presupuesto; en un borrador guardado se queda el que se ofreció, y la línea dice cuál le toca ahora por si se quiere poner. Al cambiar de
  cliente pasan a ser los del otro. Si la tarifa no deja cambiar el precio, solo vale el suyo o el que ya tenía.
- **Totales** con sus impuestos y el recargo de equivalencia, y lo que pesa y abulta. El impuesto del plástico se avisa: lo añade la factura.

| Estado | Qué significa | Qué se puede hacer |
|---|---|---|
| **Borrador** | El cliente aún no lo tiene | Cambiarlo entero, borrarlo, enviarlo, aceptarlo, rechazarlo |
| **Enviado** | Lo tiene y se espera su respuesta | Darle más días, versión nueva, volver a borrador, aceptarlo, rechazarlo |
| **Caducado** | Enviado (o en borrador) y pasado su día | Lo mismo; avisa antes de aceptarlo |
| **Pedido en parte · Entregado en parte** | Aceptado, y le queda algo por pedir | Pedir o entregar lo que falta, o darlo por cerrado |
| **En pedido · Entregado · Facturado** | Aceptado del todo: en qué acabó | Copiarlo |
| **Rechazado** | Dijo que no, con el motivo | Volver a abrirlo, versión nueva |
| **Sustituido** | Hay una versión más nueva | Consultarlo |

- **Enviar.** Al mandarlo por correo queda `Enviado`, con el día y a quién. Si se le dio en mano, **«Marcar como enviado»** lo anota sin mandar nada. El portal del cliente enseña los
  enviados, los aceptados y los rechazados, nunca los borradores.
- **Versiones.** Lo que ya tiene el cliente no se cambia: se hace **otra versión** con el mismo número («P2026/000012 v2»), en borrador y con los mismos precios. La anterior queda
  `Sustituido`, su PDF lo dice con un sello, y no se puede aceptar. Si se borra la nueva, la anterior vuelve a valer.
- **Aceptar** es un solo botón que pregunta qué se hace: un **pedido con todo** (con su fecha de entrega y el número de pedido del cliente, confirmado o en borrador), un pedido **con una
  parte**, un **albarán**, o la **factura** ya, que siempre es del presupuesto entero. Si después se cancelan sus pedidos, se anula su factura o se anulan sus albaranes sin que quede nada
  suyo en ninguno, vuelve a estar pendiente, como estaba antes.
- **Notas internas**: se pueden escribir siempre, también en los cerrados.

### Lo que se acepta por partes (V2b2)

Un presupuesto se puede ir pidiendo en **varios pedidos**, y un pedido puede llevar líneas de **varios presupuestos** del cliente, junto con artículos sueltos.

- **Recuperar de sus presupuestos**, al hacer un pedido o al cambiarlo, enseña los que tienen algo pendiente y deja elegir cuánto de cada línea. Lo recuperado conserva el precio, el
  descuento, la referencia del cliente y el texto que se ofrecieron, también si el presupuesto ha caducado, que se avisa. El IVA es el que le toca hoy al cliente.
- **La cabecera** la pone el presupuesto de la primera línea en lo que el pedido no diga. Entran también **sus conceptos adicionales**: uno repetido en dos presupuestos entra una vez, y uno de
  importe fijo se cobra una sola vez por presupuesto, en el primer pedido o factura.
- **Se puede pedir más de lo que se ofreció**, al mismo precio. Del presupuesto solo cuenta lo que quedaba.
- **Pendiente** de cada línea es lo ofrecido menos lo que ya está en pedidos, lo entregado sin pedido y lo dado por cerrado. Si se baja la cantidad del pedido, se quita la línea o se
  cancela, vuelve a estar por pedir. «Cerrar pendiente» un pedido no lo devuelve: esa parte ya no la espera el cliente.
- **También se factura una parte**, sin pedido ni albarán, recuperando sus líneas en una factura nueva (ver «Hacer una factura nueva» en `facturacion.md`).
- **Pedido y albarán directo conviven**: parte puede ir en pedidos y parte entregarse sin pasar por ellos.
- **Cerrar pendiente** (`POST /presupuestos/{id}/cerrar`, líneas y motivo opcionales): el cliente ya no quiere lo que falta. Deja de ofrecerse al hacer pedidos y albaranes, y el presupuesto
  pasa a «En pedido» o «Entregado». Se deshace con **Volver a abrir**. Si no se ha aceptado nada, se rechaza.
- La lista tiene el filtro **Aceptados en parte**, y la ficha dice de cada línea cuánto va en pedidos, cuánto se ha entregado y cuánto falta.

Migración `PresupuestoPorPartes`: enlaza las líneas de los pedidos hechos desde un presupuesto con las suyas. Lo que no se llegó a pedir de los de antes queda cerrado, con el motivo «No se
incluyó en el pedido»; se puede volver a abrir.

Migración `PresupuestoCompleto`. Los presupuestos de antes conservan su número y su estado: los que estaban en borrador siguen en borrador, así que **dejan de verse en el portal hasta
que se envíen o se marquen como enviados**. Sin cabecera propia, vale la habitual del cliente.

## Pedido de venta

Segundo eslabón. Se crea directamente o **desde uno o varios presupuestos**, enteros o en parte, congela el
nombre del cliente y se numera con su [serie](numeracion-series.md) (`PV` de fábrica).

Lo de un presupuesto **se pide una sola vez**: cada línea del pedido sabe de cuál sale y le descuenta lo que se
lleva. Convertir otra vez el mismo presupuesto (`/desde-presupuesto`) hace un pedido con lo que le quede; si no
le queda nada, 409. Con algo en pedidos ya no se puede facturar entero aparte. Si el pedido se **cancela**, lo que
no haya salido vuelve al presupuesto; si no queda nada suyo en ningún sitio, vuelve a estar pendiente, como antes
de aceptarlo. Lo mismo al **anular la factura** que salió directamente de un presupuesto.

Estados: `Borrador → Confirmado → Servido → Facturado`, más `Cancelado`.

- `Servido`: pedido en curso, con algo entregado o facturado pero no todo facturado.
- `Facturado`: todo el pedido está facturado.

Cada línea guarda la cantidad, el precio, el descuento y el código de IVA, y lleva el seguimiento de lo
**servido** y lo **facturado**. Se puede cancelar mientras no esté facturado entero.

### El pedido entero, en su pantalla (V2a)

**Ventas › Pedidos de venta** (`/pedidos-venta`) lista los pedidos con lo que le falta a cada uno por servir y por facturar (lo entregado sin factura), y avisa del que va con
retraso. Se busca por estado, almacén, fechas, día de entrega, urgentes y texto (número, referencia, cliente, quien lo pidió y artículos). Cada pedido se abre a página completa.

- **Cabecera.** Fecha y día de entrega, número de pedido del cliente, **quién lo ha pedido** y **por dónde ha llegado** (teléfono, correo, WhatsApp, portal, comercial, mostrador u
  otra), **urgente**, almacén, comercial, **forma de pago**, centro de coste, dirección de envío, transportista, portes, Incoterm, observaciones (se imprimen) y **notas internas** (no).
- **Al empezarlo** (`GET /pedidos-venta/nuevo?clienteId=`) trae lo habitual del cliente: comercial, transportista o el de su ruta, portes, Incoterm, cómo paga, sus observaciones y,
  como día de entrega, el próximo en que sale su ruta. Enseña los pedidos que aún tiene por entregar, para no apuntarlo dos veces, y avisa si otro lleva ya el mismo número suyo.
- **Repetir** abre uno nuevo con las mismas líneas a los precios de hoy.
- **Guardar y confirmar** es una sola acción (`Confirmar: true`, al crearlo o al cambiarlo): si el riesgo del cliente lo para, no se guarda nada a medias.
- **Se cambia mientras quede algo por facturar** (`PUT /pedidos-venta/{id}`, que lleva el pedido entero: lo que no se manda queda vacío; sin `Lineas` ni `Cargos`, siguen los que tiene).
  De una línea que ya ha salido solo cambian el texto y la cantidad, sin bajar de lo entregado; para otro precio se añade otra línea. La fecha no cambia de año ni con algo entregado. Con
  algo entregado, los conceptos adicionales se quedan como estaban.
- **Lo reservado le sigue**: al cambiar cantidades o almacén se aparta o se suelta solo la diferencia. Pedir más vuelve a pasar por el riesgo y los bloqueos del cliente; pedir menos, no.
- **Cerrar pendiente** (`POST …/dar-por-servido`, líneas y motivo opcionales): lo que falta ya no se entrega. Deja de reservarse, de contar en el riesgo y de sumar en el total, y si todo lo
  demás está facturado el pedido queda facturado. Se deshace con **Volver a abrir** (`POST …/reabrir`). Si no ha salido nada, se cancela.
- **Totales** con sus impuestos, y lo que pesa y abulta la mercancía. El impreso y la pantalla dicen lo mismo.

**La forma de pago del pedido manda.** Pasa a su albarán, donde se puede cambiar, y a su factura con sus vencimientos. Vacía, es la de la ficha del cliente en el momento de facturar. Al
facturar juntos albaranes que se pagan de distinta manera hay que decir cuál vale (`albaranventa.formas_pago`); la facturación en bloque hace una factura por cada una.

Todo lo que cambia un pedido (confirmar, cancelar, entregar, facturar) espera su turno: dos personas a la vez no reservan ni entregan dos veces.

Migración `PedidoVentaCompleto`. Los pedidos de antes quedan sin forma de pago propia (la del cliente), sin vía y sin nada dado por servido.

## Albarán de entrega

Tercer eslabón. Documenta qué y cuánto se entrega al cliente. Al crearse actualiza las cantidades servidas
de sus pedidos y presupuestos (no se puede entregar más de lo que les falta). El albarán es la **salida real
de existencias**: descuenta lo entregado del inventario y consume la reserva de cada pedido (ver
`inventario.md`). Numera por empresa · ejercicio (`TipoDocumento.AlbaranVenta`).

### Cómo se hace (V1a2)

Hay tres caminos y llevan al mismo albarán (`CrearAlbaranVenta`):

- **Albarán nuevo** (`POST /albaranes-venta`), para un cliente. Cada línea es un artículo, un texto sin artículo, o
  una línea recuperada de un pedido o de un presupuesto suyo. Se pueden mezclar, y de varios documentos a la vez.
- **Entregar un pedido** (`POST /pedidos-venta/{id}/entregar`, o el botón «Entregar» del pedido).
- **Entregar un presupuesto** sin pasar por un pedido (al aceptarlo, «Entregar con albarán»). Desde la primera entrega
  ya no se puede cambiar, rechazar, convertir en pedido ni facturar entero: lo que falta se recupera en otro albarán.

`GET /albaranes-venta/nuevo?clienteId=` da con qué se empieza: la cabecera habitual del cliente y sus documentos con
algo por entregar.

- **Precio.** Lo recuperado lleva el que se acordó. Un artículo suelto lleva el que le toca al cliente ese día por esa
  cantidad; se puede escribir otro si su tarifa lo deja, o dejarlo **sin precio** (`sinPrecio`) para ponerlo después.
- **Cabecera.** Lo que no se dice lo pone el primero de sus pedidos que lo diga; si no sale de ningún pedido, la ficha
  del cliente. Para que no lleve nada se manda vacío (`""` o el identificador a ceros).
- **Almacén.** Siempre queda escrito de cuál ha salido. Si no se elige: el que lo tenía reservado para el pedido, o el
  que pueda servirlo todo. Solo queda en blanco cuando hay que juntarlo de varios.
- **Lote.** Se elige en cada línea o se deja «El que toque» (FEFO o FIFO, según el artículo). El elegido manda sobre la
  reserva. Se rechaza si está bloqueado o no hay bastante; uno caducado sí sale si se elige. En un kit no se elige.
- **Qué sale del almacén.** Lo que lleva control de stock y lo que, sin llevarlo, haya entrado alguna vez en él. Un
  servicio no se mueve.
- **Riesgo.** Lo que no viene de un pedido confirmado cuenta como venta nueva en el límite del cliente.
- Los pedidos y presupuestos se toman bajo el mismo cerrojo que la numeración: dos albaranes a la vez no entregan
  dos veces la misma línea.

### Precios y estado (V1a1)

Cada línea del albarán guarda **su propio precio**, descuento e IVA (los del pedido al entregar), el coste
del artículo ese día y cuánto se ha facturado de ella. La factura lleva los precios del albarán, no los del
pedido.

| Estado | Qué significa |
|---|---|
| `PendienteValorar` («Sin precio») | Alguna línea no tiene precio. Hasta ponerlo no se factura. |
| `PendienteFacturar` («Sin facturar») | Con todos sus precios y nada facturado. |
| `FacturadoParcial` («Facturado en parte») | Se ha facturado una parte. |
| `Facturado` | Todo facturado. |
| `Devuelto` | Ha vuelto entero sin facturarse: no queda nada que facturar (ver `devoluciones-venta.md`). |
| `SinFactura` («Cerrado sin factura») | Lo que quedaba no se va a cobrar (muestra, reposición, regalo), con su motivo. Se puede volver a abrir. |
| `Anulado` | La mercancía volvió al almacén. Conserva su número. |

- **Cambiar** (`PUT /albaranes-venta/{id}`): la cabecera entera y, si se mandan, las líneas (`lineas`, todas: la que
  falta se quita), el día y el almacén. Se pueden cambiar cantidades, lotes y precios, y añadir o quitar líneas de lo
  que aún no se ha facturado. En el almacén **solo se mueve la diferencia**, y lo que se quita vuelve a su lote y queda
  otra vez por servir en su pedido. Lo que devolvió una rectificativa no se toca.
- Si va en una **carta de porte**, no se cambia lo que se entrega ni de dónde sale (`albaranventa.con_carta`): se
  anula antes la carta. El precio y el resto de la cabecera, sí.
- Los precios que la tarifa del cliente no deja tocar se rechazan igual que en el pedido.
- Si la empresa **contabiliza los albaranes**, cambiar un precio rehace el asiento: se revierte el anterior y se
  hace el nuevo con la fecha del día del cambio.
- **Anular**: solo lo que no se ha facturado y no va en una carta de porte emitida. La mercancía vuelve al almacén
  y al lote de donde salió, y lo entregado queda otra vez por servir en su pedido, reservado de nuevo.
- **Cerrar sin factura** pide el motivo. Si después se anula la factura de un albarán, el albarán se reabre solo.

### Facturar albaranes

`POST /albaranes-venta/facturar` hace **una factura con uno o varios albaranes del mismo cliente**, enteros o con
la cantidad que se diga de cada línea.

- Las líneas van agrupadas por albarán, y la factura guarda de cuál es cada una (`LineaFactura.AlbaranId`, número y
  fecha). El impreso y la pantalla dicen «Albarán X del dd/mm/aaaa».
- Si en la misma factura va **algo más** (un artículo suelto, un pedido, un presupuesto), «Añadir línea a la factura» lleva los albaranes elegidos a una factura nueva.
- La cabecera de la factura es lo que los albaranes tienen en común; lo que no coincide lo pone la ficha del cliente.
- La fecha de operación es la de la última entrega. La factura no puede ser anterior a ella.
- Los cargos de cada pedido, de cada presupuesto y de cada albarán van sobre lo que se factura de él. Los de importe fijo, una sola vez.
- La factura y lo que se anota en albaranes y pedidos se guardan juntos. Dos facturas a la vez del mismo albarán no
  lo duplican: la segunda responde 409.
- Si llevan lo de varios pedidos, el botón «Facturar» deja elegir **cuántas facturas** se hacen: una con todo, una por pedido, por número de pedido del cliente,
  por dirección o por albarán. Empieza por lo que diga la ficha del cliente y enseña lo que saldría antes de emitir (la misma propuesta de «Facturar en
  bloque», con `albaranIds`: solo esos albaranes y sin mirar cada cuánto se le factura).
- Una factura solo puede reunir entregas de un mismo mes natural (art. 13 del RD 1619/2012). Aquí la pantalla lo
  **avisa**; al facturar en bloque se reparten solas en una factura por mes.

### Un albarán y una factura por pedido, y la traza (V1b5)

**Cómo lo quiere cada cliente** está en su ficha (pestaña Comercial), por separado para albaranes y facturas:

| En la ficha | Valores | Quién lo usa |
|---|---|---|
| «Agrupación de pedidos en albaranes» (`AgrupacionAlbaran`) | Le da igual · Uno por pedido · Todos en uno | Entregar en bloque, y el aviso del albarán hecho a mano |
| «Agrupación de albaranes en facturas» (`AgrupacionFactura`) | una con todo, por dirección, por pedido, por referencia, por albarán | Facturar en bloque y el botón «Facturar» |

- Al **entregar en bloque**, a cada cliente se le hacen los albaranes como los quiere; lo que se elige arriba vale para los que les da igual.
- Al hacer **un albarán a mano**, si el cliente quiere uno por pedido y se recuperan líneas de varios, la pantalla lo avisa. No lo impide: puede haberlo pedido así ese
  día. Al que los quiere juntos se le ofrece añadir lo que tenga pendiente en otros pedidos.
- Aunque un albarán junte varios pedidos, la factura **se puede partir por pedido** y cada una lleva solo sus líneas.

**El número de pedido del cliente** (`PedidoVenta.Referencia`, hasta 60 caracteres) se escribe al hacer el pedido o después, mientras no esté facturado del todo ni
cancelado (`PUT /pedidos-venta/{id}/referencia`). De ahí pasa solo:

- al albarán, como «Referencia del cliente» (si junta varios, todas, separadas por comas), y se puede cambiar;
- a cada línea de la factura, y a su cabecera cuando es la misma para todo;
- al PDF del pedido, del albarán y de la factura, que dicen en cada grupo de líneas «Albarán X del dd/mm/aaaa · Pedido Y · Su ref.: Z»;
- a la factura electrónica (`facturae.md`), al portal del cliente y a los listados. La lista de facturas busca por él, por el pedido y por el albarán.

La factura guarda **en cada línea** su albarán, su pedido y la referencia del cliente, con el número que tenían al emitirla: cambiarlos después no toca la factura.

**Documentos relacionados.** El presupuesto, el pedido, el albarán, la carta de porte y la factura enseñan la cadena entera, de punta a punta, con enlace a cada
documento: presupuestos → pedidos → albaranes → cartas de porte → facturas → reclamaciones → devoluciones → rectificativas. Los anulados también salen, marcados, porque existieron. Si hay duda de cuál
sale cada uno, lo dice, y el que va a medias también («Servido en parte»). API: `GET /ventas/traza?tipo=Pedido&id=…` (`Presupuesto`, `Pedido`, `Albaran`, `CartaPorte`, `Factura`, `Reclamacion`, `Devolucion`, `Rectificativa`), con el
permiso de leer ventas.

- Migraciones `AlbaranesPorPedido` (Terceros) y `TrazaPedidoEnFactura` (Facturación). Las facturas de antes no se tocan: están emitidas. Su traza sale igual por sus
  albaranes y pedidos; lo que no llevan es el número del pedido impreso en cada línea.

### Se entrega a uno y se factura a otro (V2d1)

Las tiendas de una cadena, las delegaciones o los socios reciben, y paga la central. En la ficha del cliente que recibe, pestaña **Comercial**, **«Facturar a»** dice quién (`Cliente.FacturarAId`);
en la del que paga sale la lista de los que se le facturan. No se encadenan: a quien ya se factura a otro no se le puede facturar nada de un tercero.

El presupuesto, el pedido y el albarán salen con el que diga la ficha, y se puede cambiar en cada uno (`FacturarAId`, `FacturarANombre`), también para facturar al mismo que recibe.
Lo que se recupera de otro documento trae el suyo.

| De quien **recibe** | De quien **paga** |
|---|---|
| Precios, tarifa, sus referencias y sus lotes | NIF y domicilio de la factura |
| Dirección, transportista, portes, Incoterm y almacén | IVA, recargo de equivalencia, IRPF e impuesto de los envases |
| Comercial y su comisión | Forma de pago, días de pago, pronto pago y cuenta de cobro |
| Cargos que van dentro del precio o al coste | Cargos «aparte» que se añaden al facturar |
| Serie del pedido y del albarán, y cómo quiere sus albaranes | Serie de la factura, cada cuánto y cómo se agrupa |
| Movimientos del almacén, reservas y carta de porte | Riesgo, cartera, vencimientos y correo de la factura |

- **Hasta cuándo se cambia**: en el presupuesto, mientras es borrador; en el pedido, mientras no se haya entregado ni facturado nada (`pedidoventa.pagador_con_entregas`); en el albarán,
  mientras no se haya facturado nada (`albaranventa.pagador_facturado`).
- **Si el IVA de los dos no es el mismo** (uno de fuera, exento, con inversión del sujeto pasivo…), al cambiar de pagador se vuelve a poner el IVA de las líneas que nadie había tocado, y se avisa.
- **Facturar**: los albaranes se juntan por quien paga, así que en una factura caben los de varias tiendas. Cada línea guarda quién la recibió (`LineaFactura.EntregadoAId`,
  `EntregadoANombre`), y sale en la factura junto al albarán y al pedido. Los de pagadores distintos no se juntan (`albaranventa.varios_pagadores`).
- **Factura a mano** de un cliente que se factura a otro: la pantalla lo dice y ofrece hacerla a nombre del que paga. No se cambia sola: quien la escribe puede quererla así.
- **Quien paga está de baja, bloqueado o es potencial**: no se puede poner en un documento nuevo. Se puede dar de baja aunque pague lo de otros; el siguiente documento lo dirá.
- **Impresos**: el presupuesto, el pedido y el albarán llevan «Cliente» y «Facturar a», cada uno con su domicilio.
- **Portal**: el que recibe ve sus presupuestos, pedidos y albaranes; el que paga, las facturas.
- Migraciones `ClienteSeFacturaA` (Terceros) y `FacturarAOtroCliente` (Facturación). En lo que ya había nadie paga lo de otro.
- **Todavía no**: la rectificativa no dice en cada línea quién la recibió, y las ventas de los informes van por quien paga.

### En la moneda del cliente (V2d2b)

A quien no paga en euros se le hacen el presupuesto, el pedido, el albarán y la factura en su moneda. En la ficha del cliente, pestaña **Comercial**, **«Divisa»** dice en cuál
(`Cliente.Divisa`; vacía = euros); la propone el del que paga y se puede cambiar en cada documento (`Divisa`, `Cambio`). El cliente ve su moneda en todo; la empresa lleva sus cuentas en euros.

**A qué cambio va** (`MonedasDeVenta`, `MonedaDocumento`): las unidades que se dan por un euro.

| Cómo | Qué cambio lleva | Al documento siguiente |
|---|---|---|
| Sin decir nada | El que hay en **Divisas** el día del documento; en la factura, el del día de la operación (art. 79.Once de la Ley del IVA) | Cada uno, el de su día |
| Acordado con el cliente (`CambioPactado`) | El que se escriba, haya o no uno en Divisas | Pasa tal cual hasta la factura |

- Sin cambio para ese día no se hace el documento (`divisa.sin_tasa`): la pantalla deja **ponerlo ahí mismo** a quien puede. Si el último es de hace más de una semana, o el acordado se aleja del
  que hay, se hace y se avisa.
- **Precios**: los de una tarifa en esa moneda van exactos; los que están en euros se convierten, con cuatro decimales. Los conceptos adicionales de importe también; los de tanto por ciento no cambian.
- **Al cambiar de moneda** un documento, lo que no se escriba de nuevo se pasa a la nueva. Al cambiar solo el cambio, los precios se quedan: son los que se le han dicho.
- **Hasta cuándo se cambia la moneda**: en el pedido, mientras no se haya entregado ni facturado nada (`pedidoventa.divisa_con_entregas`); en el albarán, mientras no se haya facturado
  (`albaranventa.divisa_facturado`). El cambio se puede corregir después.
- **Lo que sale de un documento va en su moneda** (`<documento>.otra_divisa`) y no se juntan dos monedas (`<documento>.varias_divisas`). Al facturar en bloque sale una factura por cada una.
- **Listas, riesgo, ficha de situación y analítica** suman en euros; el importe en la otra moneda sale debajo del de cada documento. La traza enseña cada uno en la suya.
- **Portal**: ve el catálogo, pide y mira sus documentos en su moneda. Mientras no haya un cambio para ella, en euros.
- **Impresos**: con el código de la moneda. La factura lleva además su contravalor en euros (ver `facturacion.md`).
- Van siempre en euros los tickets, las facturas de proyecto y las remesas de recibos. No se admiten monedas sin céntimos (yen, won, corona islandesa).
- Migraciones `MonedaDelCliente` (Terceros) y `MonedaDeLosDocumentosDeVenta` (Facturación). Lo que ya había queda en euros.

El **idioma** en el que recibe todo esto también se pone en su ficha: ver `idiomas-documentos.md`.

### Entregar pedidos en bloque (V1b3)

**Ventas › Entregar pedidos en bloque** (`/entregas-bloque`, y el botón «Entregar en bloque» de Pedidos) hace de una vez los
albaranes de los pedidos pendientes. Primero reparte lo que hay en el almacén y enseña los albaranes que saldrían; después hace los
que se dejen marcados.

- **Fecha de entrega.** El pedido guarda para qué día lo quiere el cliente (`FechaEntrega`): al hacerlo, desde un presupuesto o después
  (`PUT /pedidos-venta/{id}/fecha-entrega`), mientras le quede algo por entregar. No puede ser anterior al pedido. Se imprime en el pedido,
  y la lista la pone en rojo si ya ha pasado.
- **Qué pedidos.** Los confirmados con algo por entregar cuyo día ya toca; sin día acordado, vale el del pedido. Se puede filtrar por cliente, tipo,
  zona, comercial, transportista y almacén. Los que son para después se cuentan, pero no gastan mercancía.
- **Agrupación** (`RepartoDeStock`). Por orden de día de entrega y, a igualdad, de pedido. Cada uno cuenta con lo que tiene reservado y
  con lo que queda libre; lo que otro cliente tiene apartado no se toca. Hay tres maneras: lo que haya de cada pedido, solo los pedidos
  que se puedan servir completos, o todo aunque el almacén quede en negativo. Las líneas sin existencias (portes, servicios) acompañan
  a la mercancía: no salen solas si no hay nada que entregar.
- **A mano.** En cada pedido se ve lo pendiente y lo que hay, y se puede bajar la cantidad o dejarlo fuera: lo que se libera pasa a los siguientes.
- **Un albarán por pedido, o uno por cliente**, según lo quiera cada uno en su ficha; a quien le da igual, lo que se elija arriba. Se juntan si van a la misma dirección, del mismo almacén, con el mismo transportista, comercial y condiciones de entrega.
- **Fuera** quedan, con su motivo, los que no tienen nada en el almacén, los clientes bloqueados y los que se quitan a mano.
- **Al hacerlos**, cada albarán va por su cuenta. Si mientras tanto alguien se ha llevado la mercancía, ese no se hace y dice cuánto hay
  (409 `albaranventa.no_hay_bastante`), salvo que se haya elegido entregar todo.
- Con los hechos, **Imprimir en un PDF** da un solo PDF (`POST /albaranes-venta/impresion`, hasta 300) y **Enviar por correo** manda cada uno a
  su cliente. Lo mismo se puede hacer en la lista de albaranes.
- Máximos: 300 albaranes por propuesta (si hay más, se dice cuántos) y 25 por petición. La pantalla los pide de cinco en cinco y se puede parar.
- Con 590 pedidos pendientes de 200 clientes, la propuesta tarda unos 0,3 segundos.
- API: `POST /albaranes-venta/entregas/propuesta` (no guarda nada) y `POST /albaranes-venta/entregas`. Migración `FechaEntregaPedido`.

### Facturar en bloque (V1b1)

**Ventas › Facturar en bloque** (`/facturacion-bloque`) factura de una vez los albaranes pendientes. Primero enseña las
facturas que saldrían y después emite las que se dejen marcadas.

- **Cómo quiere sus facturas cada cliente** está en su ficha (pestaña Comercial): cada cuánto (mes, quincena, semana o
  día) y qué albaranes van juntos (todos, por dirección de envío, por pedido, por referencia o uno por factura). Se puede
  usar otro reparto para una tanda sin tocar las fichas.
- **Nunca se mezclan** entregas de meses distintos (la semana que cae entre dos meses se parte) ni de comerciales
  distintos, porque la comisión sale de la factura. Un albarán con líneas de dos pedidos se reparte si se factura por pedido.
- **La propuesta** se calcula con el mismo código que la factura (`EmitirFactura.PreverAsync`): importes, vencimientos, forma de
  pago y riesgo son los que tendrá. No guarda nada. Cada factura avisa de lo que haya que saber: avisos del cliente, límite de
  riesgo, fuera de plazo (el día 15 del mes siguiente, art. 11 del RD 1619/2012) o periodo sin terminar (sale sin
  marcar). También avisa si la serie ya tiene facturas de una fecha posterior.
- **Fuera** quedan los albaranes con líneas sin precio y los que se quiten a mano, con su motivo a la vista.
- **Al emitir**, cada factura va por su cuenta (`IEjecutorAislado`): si una falla, se dice por qué y se sigue. La petición lleva
  el total que se enseñó; si mientras tanto ha cambiado un precio, no se emite (409 `factura.total_distinto`) y no gasta número.
  La pantalla las pide de cinco en cinco: enseña por dónde va y se puede parar.
- **Los portes de un pedido** que se reparte en varias facturas van solo en la primera (`SinCargosFijosDe`).
- Con las emitidas, **Imprimir en un PDF** da un solo PDF (`POST /facturas/impresion`, hasta 300) y **Enviar por correo** manda cada
  una a los emails para facturas de su cliente y dice cuáles no han salido. Lo mismo se puede hacer en la lista de facturas.
- Con la empresa en modo «bloquear» por riesgo, hay que pedir expresamente que se facture a quien lo supera, y tener permiso.
- Máximos: 300 facturas por propuesta (si hay más, se dice cuántas) y 25 por petición de emisión.
- La propuesta se calcula en hasta cuatro partes a la vez (`CalcularFacturasDeAlbaranes`), con las facturas de un cliente siempre en la
  misma: 300 clientes con 1.200 albaranes tardan unos 2 segundos. Los artículos de un documento se leen en una consulta y los tipos de
  IVA de la empresa una vez por petición, también al emitir una factura suelta.

La **facturación periódica** (`facturas-periodicas.md`) también emite cada factura por separado: la que falla no deja nada a medias en las demás.

### Documentos pendientes (V5a)

**Ventas › Análisis › Documentos pendientes** (`/documentos-pendientes?ver=presupuestos|pedidos|albaranes`) reúne lo que
espera algo. Las tres clases comparten filtros (cliente, comercial, zona de reparto, fechas y texto; en pedidos y
albaranes, también el almacén), agrupación con subtotales, impreso en detalle o en resumen y hoja de cálculo. Las cifras
de cabecera son también filtros. La dirección conserva lo que se está viendo, para guardarla o volver a ella.

- **Presupuestos**: sin enviar, enviados, próximos a caducar (7 días), caducados y aceptados en parte, con los días desde
  el envío y hasta el fin de la validez. De uno aceptado en parte cuenta lo que falta por pedir. Con varios a la vez:
  enviar por correo, imprimir, modificar la validez, rechazar y cerrar lo pendiente.
- **Pedidos**: una fila por línea pendiente de servir, con lo servido, los días de retraso, los kilos netos y las
  existencias que la cubren. Las existencias se reparten entre todos los pedidos en el mismo orden que al entregar en
  bloque (urgentes y, después, fecha de entrega) y antes de filtrar, así que no cambian con los filtros. Agrupado por
  artículo suma lo pendiente, lo disponible y lo que está por recibir de proveedores. Sin fecha de entrega, el filtro por
  fechas usa la del pedido.
- **Albaranes**: los no facturados, o facturados en parte, con los días desde la entrega y el **plazo de factura**: el
  día 15 del mes siguiente o, si se factura a un particular, el último del mes (arts. 11.1 y 13.2 del RD 1619/2012).
- Los pedidos y albaranes seleccionados, hasta 200, pasan a **Entregar pedidos en bloque** (`?pedidos=`) y a **Facturar en
  bloque** (`?albaranes=`), que preparan solo esos.

La cartera es `CarteraDePedidos` (Facturación) y el informe, `ConsultarDocumentosPendientes` (Informes). Lee hasta 5.000
documentos de cada clase; si hay más, lo avisa.

### Análisis de ventas (V5b)

**Ventas › Análisis › Análisis de ventas** compone informes de facturación, albaranes, pedidos, presupuestos y devoluciones con
las dimensiones y medidas que se elijan, comparados con el año o el periodo anterior, y con 35 informes ya preparados. Ver
[informes](informes.md#análisis-de-datos-v5b).

### Impreso, correo y portal

- El albarán se imprime **sin precios**, salvo que la ficha del cliente diga «Albaranes con precios»
  (`Cliente.AlbaranValorado`). En cada uno se puede pedir lo contrario: `GET /albaranes-venta/{id}/pdf?valorado=true|false`.
- Al enviarlo se eligen los emails del cliente, y se pueden escribir otros.
- El portal del cliente enseña el importe de los albaranes solo a quien los pide con precios.

### Pantalla

**Ventas › Albaranes** (`/albaranes`): lista con filtros (texto, estado, almacén y fechas; «Pendientes de facturar»
junta todo lo pendiente), PDF y hoja de cálculo, y la factura de los que se marquen. Cada uno se abre en su ficha,
con lo que se entregó y sus lotes, el envío y las notas. Pedidos, facturas, cartas de porte, la situación y el riesgo
del cliente enlazan con él. `/facturas/{id}` y `/pedidos-venta/{id}` abren también el documento directamente.

**+ Nuevo albarán** abre uno en blanco: se elige el cliente y se añaden artículos (buscando o con el lector), líneas
sin artículo o lo que se recupere de sus pedidos y presupuestos, eligiendo cuánto de cada línea. La tabla avisa de lo
que no hay en el almacén y de lo que pasa de lo pedido, y una línea se puede servir de dos lotes. La dirección de envío
se elige entre las del cliente o se escribe otra. La misma tabla sirve para cambiar un albarán ya hecho.

## Facturación del pedido

`POST /pedidos-venta/{id}/facturar` genera una **factura real** reutilizando `EmitirFactura` (con su
numeración fiscal, huella VeriFactu, vencimientos y contabilización). La factura lleva el recargo de
equivalencia si el cliente está en el régimen según su ficha (ver `facturacion.md`), también sobre los
cargos del pedido.

**Qué se factura:**

- **Con albaranes:** se factura **lo entregado y aún sin facturar** de todos sus albaranes, al precio de cada uno.
  La línea de factura lleva esa cantidad como `CantidadEntregada`, así que la factura no vuelve a sacar
  stock. Lo que falte por entregar se factura cuando se entregue, en otra factura.
- **Sin ningún albarán (venta directa):** se factura **todo el pedido**. La mercancía sale del almacén
  con la factura y las líneas quedan servidas.
- Si todo lo entregado ya está facturado, responde 409 `pedidoventa.nada_que_facturar` («Entrega con un
  albarán lo que falta para poder facturarlo»). También es 409 un pedido en borrador, cancelado o ya
  facturado entero.

Cada factura queda anotada en el pedido (tabla `facturacion_pedido_venta`: factura, línea, cantidad
facturada y la parte servida con la propia factura). `FacturaIds` las devuelve de la primera a la
última, y `FacturaId` es la última.

`HayQueFacturar` dice si el botón **Facturar** tiene algo que hacer. La UI lo usa para mostrarlo, con el
texto «Facturar entregas» cuando hay albaranes.

**Conceptos adicionales** (`conceptos-adicionales.md`): los de **importe fijo** (portes, embalaje…) van **solo en la primera factura**; `FacturaCargosId` anota cuál fue. Los
demás van en cada factura, sobre lo que lleve.

Las reservas que queden vivas se liberan cuando ya no queda nada por servir.

**Anular** una factura de pedido (`POST /facturas/{id}/anular`) **libera el pedido**:

- Lo facturado vuelve a estar pendiente de facturar. Si la factura llevaba los cargos fijos, la
  siguiente los vuelve a llevar.
- Lo entregado con albarán sigue entregado; el albarán vuelve a estar por facturar.
- En una venta directa, la mercancía vuelve al almacén con la anulación, la línea vuelve a quedar
  pendiente de servir y el stock **se vuelve a reservar** para el pedido.
- El estado se recalcula (`Confirmado` / `Servido`).

Las facturas anuladas antes de este cambio se liberan al migrar (`FacturacionPorEntregasYPresupuestoUnico`).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/presupuestos` | `factura.leer` | Todos los presupuestos. |
| `GET` | `/presupuestos/lista` | `factura.leer` | La lista, hasta 1.000. Filtros: `desde`, `hasta`, `caducaHasta`, `clienteId`, `situacion` (`Abiertos`, `Borradores`, `Enviados`, `Caducados`, `Aceptados`, `AceptadosEnParte`, `Rechazados`, `Sustituidos`), `comercialId`, `texto`. |
| `GET` | `/presupuestos/nuevo?clienteId=` | `factura.leer` | Lo habitual del cliente, cuántos días vale y los que tiene sin contestar. |
| `GET` | `/presupuestos/{id}` | `factura.leer` | Con su cabecera, sus líneas, sus totales, lo que pesa y sus versiones. |
| `POST` | `/presupuestos` | `factura.emitir` | Lo crea en borrador. **201** |
| `PUT` | `/presupuestos/{id}` | `factura.emitir` | Lo cambia entero, mientras es un borrador. Sin `cabecera`, sigue la que tiene. |
| `DELETE` | `/presupuestos/{id}` | `factura.emitir` | Borra un borrador; si era otra versión, la anterior vuelve a valer. |
| `PUT` | `/presupuestos/{id}/seguimiento` | `factura.emitir` | Hasta cuándo vale (mientras no conteste) y las notas internas. |
| `PUT` | `/presupuestos/{id}/validez` | `factura.emitir` | Solo hasta cuándo vale: las notas internas no cambian. |
| `POST` | `/presupuestos/impresion` · `/pedidos-venta/impresion` | `factura.leer` | Un solo PDF con varios (`ids`, hasta 300). |
| `POST` | `/presupuestos/{id}/enviado` · `/borrador` · `/reabrir` | `factura.emitir` | Ya lo tiene el cliente; vuelve a ser un borrador; un rechazado vuelve a estar pendiente, y lo dado por cerrado, por pedir. |
| `POST` | `/presupuestos/{id}/cerrar` | `factura.emitir` | Lo que falta de esas `lineas`, o de todas, ya no se espera, con su `motivo`. |
| `POST` | `/presupuestos/{id}/version` | `factura.emitir` | Otra versión, en borrador. **201** |
| `POST` | `/presupuestos/{id}/aceptar` | `factura.emitir` | Lo convierte en factura. **201** |
| `POST` | `/presupuestos/{id}/rechazar` | `factura.emitir` | El cliente no lo quiere, con su `motivo`. |
| `GET` | `/presupuestos/{id}/pdf` · `POST /…/enviar` · `GET /…/destinatarios` | `factura.leer` | El impreso, mandarlo por correo y a quién. |
| `GET` | `/pedidos-venta` | `factura.leer` | Todos los pedidos de venta, con sus líneas. |
| `GET` | `/pedidos-venta/lista` | `factura.leer` | La lista, hasta 1.000. Filtros: `desde`, `hasta`, `entregaHasta`, `clienteId`, `estado`, `pendientes` (`DeServir`, `DeFacturar`), `urgentes`, `almacenId`, `comercialId`, `transportistaId`, `via`, `texto`. |
| `GET` | `/pedidos-venta/nuevo?clienteId=` | `factura.leer` | Lo habitual del cliente, sus pedidos por entregar y sus presupuestos con algo por pedir (`documentos`). |
| `GET` | `/pedidos-venta/{id}` | `factura.leer` | Pedido con sus líneas, sus totales, lo reservado y lo que pesa. |
| `POST` | `/pedidos-venta` | `factura.emitir` | Crea un pedido con artículos y líneas de presupuestos (`presupuestoId` y `lineaPresupuestoId`); con `confirmar`, ya confirmado. **201** |
| `PUT` | `/pedidos-venta/{id}` | `factura.emitir` | Cambia el pedido entero; con `confirmar`, también lo confirma. |
| `POST` | `/pedidos-venta/{id}/dar-por-servido` | `factura.emitir` | Lo que falta de esas líneas, o de todas, ya no se entrega. |
| `POST` | `/pedidos-venta/{id}/reabrir` | `factura.emitir` | Vuelve a estar por entregar. |
| `POST` | `/pedidos-venta/desde-presupuesto` | `factura.emitir` | Crea un pedido con todo lo que le queda a un presupuesto (`fechaEntrega`, `referencia`, `confirmar`). **201** |
| `POST` | `/pedidos-venta/{id}/confirmar` | `factura.emitir` | Confirma el pedido. |
| `POST` | `/pedidos-venta/{id}/cancelar` | `factura.emitir` | Cancela el pedido. |
| `POST` | `/pedidos-venta/{id}/entregar` | `factura.emitir` | Registra un albarán de entrega. |
| `GET` | `/pedidos-venta/{id}/albaranes` | `factura.leer` | Albaranes de entrega del pedido. |
| `POST` | `/pedidos-venta/{id}/facturar` | `factura.emitir` | Factura lo entregado sin facturar (o todo el pedido, si no hay albaranes). **201** |
| `GET` | `/albaranes-venta` | `factura.leer` | Lista. Filtros: `desde`, `hasta`, `clienteId`, `estado`, `pendientes`, `pedidoId`, `almacenId`, `comercialId`, `transportistaId`, `texto`. También `/lista.pdf` y `/lista.csv` (esta con `datos.exportar`). |
| `GET` | `/albaranes-venta/{id}` | `factura.leer` | Con sus totales, sus lotes, sus pedidos, facturas y cartas de porte. |
| `GET` | `/albaranes-venta/nuevo?clienteId=` | `factura.leer` | Con qué se empieza: lo habitual del cliente y sus pedidos y presupuestos con algo por entregar. |
| `POST` | `/albaranes-venta` | `factura.emitir` | Hace un albarán con artículos y líneas de pedidos y presupuestos. **201** |
| `PUT` | `/albaranes-venta/{id}` | `factura.emitir` | Cambia la cabecera y, si se mandan, las líneas, el día y el almacén. |
| `POST` | `/albaranes-venta/facturar` | `factura.emitir` | Una factura con uno o varios (`albaranIds`), enteros o por `lineas`. **201** |
| `POST` | `/albaranes-venta/facturacion/propuesta` | `factura.emitir` | Las facturas que saldrían de los albaranes pendientes. Filtros: fechas, cliente, tipo, zona, comercial, almacén y periodicidad. No guarda nada. |
| `POST` | `/albaranes-venta/facturacion` | `factura.emitir` | Emite varias (las `peticion` de la propuesta) y dice cómo ha ido cada una. |
| `POST` | `/facturas/impresion` | `factura.leer` | Un solo PDF con varias facturas (`ids`). |
| `POST` | `/albaranes-venta/{id}/cerrar` · `/reabrir` | `factura.emitir` | Lo cierra sin factura, con su motivo, o lo vuelve a abrir. |
| `POST` | `/albaranes-venta/{id}/anular` | `factura.emitir` | Lo anula, con su motivo. |

## Persistencia

- Esquema **`facturacion`**: tablas `pedido_venta` (+ `linea_pedido_venta`) y `albaran_venta`
  (+ `linea_albaran_venta`), con RLS por empresa en los cabeceros; las líneas se protegen a través de
  su padre (filtro global de EF Core).
- Índice único `(empresa_id, ejercicio, numero)` en `pedido_venta`.
- `facturacion_pedido_venta` (dependiente del pedido): una fila por línea y factura, con `orden`,
  `factura_id`, `linea_pedido_id`, `cantidad` y `cantidad_servida_con_factura`. Lleva el índice
  `ix_facturacion_pedido_venta_factura` para encontrar el pedido de una factura al anularla.
- `pedido_venta.factura_cargos_id`.
- `linea_pedido_venta` guarda su presupuesto, la línea y cuánto se lleva de ella; `linea_presupuesto`, cuánto va en pedidos, cuánto se ha servido sin ellos y lo cerrado con su motivo.
- `presupuesto` lleva su cabecera, sus `impuestos` (jsonb), cuándo y a quién se envió, el motivo del rechazo y su `version` con la primera de ellas (`original_id`).
- `linea_albaran_venta` lleva precio (nulo = por fijar), descuento, IVA, coste y lo facturado; `facturacion_albaran_venta`
  dice cuánto se llevó cada factura de cada línea; `linea_factura` guarda su albarán.
- Migración `AlbaranesConPrecioYEstado`: a los albaranes de antes les pone el precio de su pedido, reparte entre ellos lo
  ya facturado (del más antiguo al más reciente) y les da su estado.
- Migraciones anteriores: `CicloVenta` y `FacturacionPorEntregasYPresupuestoUnico`. Esta segunda, sobre los datos
  de antes:
  - libera los pedidos y presupuestos de facturas ya anuladas;
  - anota la factura vigente de cada pedido;
  - acepta los presupuestos que ya se habían convertido en pedido.

## Tests

- **Integración**
  - `PresupuestoCompletoEndpointsTests`: cabecera habitual y heredada por el pedido, el albarán y la factura; validez por ajuste; enviado, caducado, versiones, borrado, rechazo y
    reapertura; lista y filtros; portal; PDF, totales con recargo y permisos.
  - `PresupuestoPorPartesEndpointsTests`: un presupuesto en varios pedidos y un pedido con varios presupuestos, pedir de más, cambiar y cancelar, albarán directo a la vez, cargos una
    sola vez, dar por cerrado y volver a abrir, dos pedidos a la vez y el relleno de los de antes.
  - `VentasCicloEndpointsTests`:
    - el pedido calcula el total y arranca en borrador;
    - no se factura sin confirmar;
    - el albarán actualiza lo servido y no permite entregar de más;
    - facturar un pedido confirmado genera una factura real, la enlaza y no permite refacturar;
    - se puede crear un pedido a partir de un presupuesto.
  - `FacturacionPorEntregasTests`:
    - facturación parcial en varias facturas;
    - portes solo en la primera factura;
    - anular libera el pedido sin tocar el stock entregado;
    - venta directa anulada devuelve el stock y lo vuelve a reservar;
    - un presupuesto se convierte una sola vez y la cancelación lo reabre;
    - anular la factura de un presupuesto o de un proyecto los libera;
    - el relleno de la migración.
  - `AlbaranesVentaEndpointsTests`: factura de varios albaranes o de una parte, precio propio, cierre y reapertura, anulación
    con su mercancía y su reserva, asiento rehecho, lista e impresos, carta de porte, relleno de los antiguos y dos facturas a la vez.
  - `FacturacionEnBloqueEndpointsTests`: reparto según cada ficha y el total que se enseñó, por pedido con los portes una vez, una que
    falla no frena a las demás, filtros y albaranes fuera, avisos y riesgo, impresión conjunta y permisos.
  - `EntregasEnBloqueEndpointsTests`: reparto por día de entrega y por lo que hay, tres maneras de entregar, cantidades a mano, juntar pedidos,
    reservas de otros, clientes bloqueados, lo que cambia entre la propuesta y el albarán, impresión conjunta y permisos. Cada cliente con los albaranes que
    pide en su ficha.
  - `DocumentosPendientesEndpointsTests`: existencias repartidas antes de filtrar, plazo de factura, validez cambiada sin perder las notas, varios
    presupuestos en un PDF, entrega en bloque de los elegidos, impresos, hoja de cálculo, agrupaciones no válidas y aislamiento entre empresas.
  - `TrazaVentasEndpointsTests`: la cadena entera desde cualquiera de sus documentos, con una factura anulada, una rectificativa y una carta de porte; un albarán de
    dos pedidos facturado por pedido (PDF, factura electrónica y búsqueda); factura directa de un pedido o de un presupuesto; el número del cliente y hasta cuándo se cambia.
- **Unitarios** (`PresupuestoTests`, `PresupuestoPorPartesTests`, `FacturacionPedidoVentaTests`, `AlbaranVentaTests`, `PeriodosFacturaTests`, `RepartoDeStockTests`): las mismas reglas sobre el dominio.
- **React** (`presupuestos.test.tsx`; `pedidos-venta.test.tsx`; `traza-ventas.test.tsx`; `entregas-bloque.test.tsx`; `facturacion-bloque.test.tsx`; `albaranes-venta.test.tsx`): lista, filtros, factura de varios y de una parte, ficha, motivos, impresión y envío.

  - `DivisaVentasEndpointsTests`: del presupuesto a la factura en dólares con el 303, VeriFactu y la factura electrónica en euros; cambio acordado y del día; sin cambio; pasar un pedido de una
    moneda a otra; monedas que no se juntan y una factura por cada una; vencimientos y rectificativa; tarifas y cargos; asientos; ficha e importación; portal. Las reglas, en `DivisaVentasTests`.

## Futuro (documentado)

- La factura a página completa, con toda su cabecera, sus vencimientos y la recuperación de líneas (V2c).
