# Módulo Inventario

Gestión de existencias **multi-almacén** con **ubicaciones**, movimientos (entrada, salida, ajuste
por recuento y traspaso), trazabilidad y **ubicación por defecto** del artículo. Multiempresa (RLS).

## Conceptos

- **Almacén** (`Almacen`): un local, un depósito en casa de otro, un vehículo o el tránsito, con su dirección, su contacto y cómo se
  usa. Uno por empresa es el **principal**. Ver [Almacenes y ubicaciones](#almacenes-y-ubicaciones-al1).
- **Ubicación** (`Ubicacion`): posición dentro de un almacén (p. ej. `A-01-2`), con su tipo, lo que le cabe y su puesto en el
  recorrido. Opcional: un almacén puede llevar stock sin ubicaciones.
- **Existencia** (`Existencia`): stock de un artículo en un almacén y, opcionalmente, una ubicación
  y un **lote o número de serie**. Nunca queda negativa. La existencia se identifica por
  empresa · artículo · almacén · ubicación · **lote**, así que un mismo artículo mantiene saldos
  separados por lote/serie.
- **Movimiento** (`MovimientoInventario`): registro histórico (trazabilidad) de cada entrada,
  salida, ajuste o traspaso, con cantidad **con signo** y el **lote/serie** afectado.
- **Lote / número de serie**: dimensión opcional (`Lote`, texto). El artículo declara en Catálogo si
  se traza por lote o por número de serie; Inventario lo trata como una etiqueta que segmenta el
  stock y alimenta la trazabilidad.
- **Ubicación por defecto** (`UbicacionDefecto`): dónde se guarda en un almacén un artículo, o todos los de
  una familia; **venga de quien venga** o **solo lo que sirve un proveedor**.

## Almacenes y ubicaciones (AL1)

Almacén → **Almacenes**, con una ficha a página completa: datos, dirección y contacto, uso, ubicaciones y existencias.

**El almacén**

- **Tipo**: local propio, depósito en casa de un cliente o de un proveedor (dice de quién es la casa), vehículo (con su matrícula) o
  tránsito. En el de tránsito solo se entra con un traspaso.
- **Principal**: uno por empresa; de él se parte cuando no se elige otro. Puede ser uno compartido de otra empresa del grupo. Sin elegirlo,
  un local propio que sirve ventas va antes que un depósito, un vehículo o un taller.
- **Suministra a clientes**: sin marcar (un taller, un almacén de materia prima) lo que hay cuenta en las existencias, pero ni
  se ofrece ni se reserva para vender.
- **Ubicación de entrada**: adonde va lo que llega sin ubicación y sin una habitual en su artículo o su familia.
- **Centro de coste**: se propone en lo que se consume en él si el artículo no tiene el suyo. Solo en la empresa del almacén.
- **Cuenta de existencias**: la de lo que hay en él, si se lleva aparte. Vacía, la de cada artículo. Solo en la empresa del almacén.
- **Compartido** con las empresas del grupo. Solo su empresa puede dejar de compartirlo, darlo de baja o eliminarlo, y no puede dejar de
  compartirlo mientras otra tenga allí existencias.
- El **código** es único en todo el grupo.

**La ubicación**: zona, pasillo, estantería, altura y hueco; tipo (almacenaje, preparación, entrada, salida, cuarentena, devoluciones);
kilos, palés y metros cúbicos que admite; y su puesto en el **recorrido**. Al servir se coge primero de las de preparación y después por ese
orden, siempre dentro de lo que mande el lote (lo que antes caduca o antes entró). Lo que está en cuarentena o en devoluciones no se
sirve. La lista enseña cuántos artículos, kilos y metros cúbicos hay en cada una y avisa de la que pasa de lo que aguanta.

**Muchas a la vez**: «Crear varias» monta los códigos con tramos (`A-D`, `01-12`, `1,3,5`) en cada parte y enseña antes cuáles se crean y
cuáles ya existían; hasta 5.000. En la lista se eligen para bloquearlas, darlas de baja, eliminarlas o imprimir sus **etiquetas**, con
el código grande y en código de barras, en las mismas hojas y rollos que las de los artículos.

**Bloquear** (con su motivo) un almacén o una ubicación: no entra nada, y lo que hay dentro no se sirve, no se reserva ni se gasta al
fabricar. Sí se puede sacar, contar o llevar a otro sitio a mano, eligiendo de dónde sale. Una anulación o una devolución vuelve a su sitio
aunque esté bloqueado. Un documento de venta no admite un almacén bloqueado, de baja o que no sirve ventas; uno que ya lo llevaba desde
antes se sigue pudiendo facturar.

**Dar de baja** pide que no quede nada, ni existencias ni reservas; **eliminar**, que no se haya usado nunca. El principal no se puede ni
bloquear, ni dar de baja, ni eliminar: antes se nombra otro.

| Ruta | Qué hace |
|---|---|
| `GET` · `POST /inventario/almacenes` | Lista con ubicaciones y artículos; alta |
| `GET` · `PUT` · `DELETE /inventario/almacenes/{id}` | Ficha; el `PUT` admite solo lo que cambia |
| `PUT /{id}/principal` · `PUT /{id}/compartir` | Hacerlo principal; compartirlo o dejar de hacerlo |
| `POST /{id}/bloquear` · `/desbloquear` · `/baja` · `/reactivar` | Estados |
| `GET /{id}/ubicaciones` · `GET /{id}/contenido?ubicacionId=` | Ocupación; qué hay |
| `POST /{id}/ubicaciones/serie` | Crear varias (`previsualizar`) |
| `GET` · `POST /inventario/ubicaciones` · `GET` · `PUT /inventario/ubicaciones/{id}` | Ubicaciones |
| `POST /inventario/ubicaciones/acciones` | Bloquear, desbloquear, baja, reactivar o eliminar varias: todas o ninguna |
| `POST /inventario/ubicaciones/etiquetas/muestra` · `/pdf` | Etiquetas |

Migración `AlmacenesCompletos`. Pruebas: `AlmacenesTests`, `AlmacenesEndpointsTests` y `almacenes.test.tsx`.

## Movimientos

- **Entrada** (+): suma stock (crea la existencia si no existía).
- **Salida** (−): resta stock; falla si no hay suficiente. Con `repartir: true` y sin lote ni ubicación sale de donde haya
  por el orden del artículo (lo que antes caduca o lo que antes entró), sin tocar lo que no se sirve.
- **Ajuste** (recuento): fija la cantidad contada y registra el movimiento por la **diferencia**.
- **Traspaso**: salida en origen + entrada en destino (entre almacenes, o entre dos ubicaciones del mismo), atómico. Conserva los
  lotes; sin ubicación de destino, en otro almacén va a la habitual. Lleva motivo y referencia. Mover algo a donde ya está se
  rechaza (`inventario.mismo_sitio`).
- **Montaje**: fabrica un artículo compuesto — consume del almacén los componentes de su lista de
  materiales (Catálogo, vía el puerto `IConsultaComposicion`) y da entrada del compuesto, todo en una
  única unidad de trabajo. Es el germen del futuro módulo de producción.
- **Consumo interno** (−): material que gasta la propia empresa, con su centro de coste y/o su proyecto. Ver
  [Consumo interno](#consumo-interno-a3c2a).

## Ubicación por defecto (resolución)

Toda entrada que no dice su ubicación (recepción de compra, entrada a mano, fabricación, stock inicial, devolución de venta
cuyo sitio no se conoce, traspaso a otro almacén) va a la habitual del artículo en ese almacén (`UbicacionHabitual`). Manda lo más concreto:

1. La del **artículo**: primero la del proveedor que lo sirve y, si no, la general.
2. La de su **familia**, y si no la de la familia de encima, y así hasta arriba; en cada una, también primero la del proveedor.
3. La **ubicación de entrada** del almacén, si la tiene.
4. Sin ninguna, queda sin ubicación.

La que esté bloqueada o de baja se salta.

Así los libros van a su estantería sin decirlo en cada artículo, y el papel que llega en palés de la distribuidora se queda en
el suelo mientras el de la papelería va a la suya.

Se ponen en la ficha del artículo y en la de la familia, pestaña **Almacén**, sección «Ubicación»: la del artículo enseña
además lo que hereda y de qué familia. Se guarda la lista entera: `GET` y `PUT /inventario/ubicaciones-defecto/productos/{id}` y
`/familias/{id}`, con `{ reglas: [{ almacenId, ubicacionId, proveedorId }] }`. La ubicación tiene que ser del almacén
(`ubicacion_defecto.otro_almacen`) y no puede haber dos para el mismo almacén y proveedor (`ubicacion_defecto.repetida`; también
lo impide la base de datos). No impiden eliminar un artículo o una familia sin usar: se van con él.

## Existencias de la empresa y del artículo

La pantalla **Stock** enseña las existencias de tres maneras: **por artículo** (un renglón por cada uno, en todos los almacenes o en el que se elija),
**por almacén** o **por ubicación y lote**. De cada una: lo que hay, lo que está en reservas, lo que no se puede servir (caducado, bloqueado, con poca vida
o donde no se vende), lo **disponible**, lo que va a entrar (pedido a proveedores, en fabricación, de camino desde otro almacén) y a salir (pedido por
clientes, para fabricar), lo que **quedará**, el mínimo de sus niveles, el coste y el valor. Las columnas sin nada no se ven.

Se puede ver lo que hay, todos los artículos, los agotados, los que no tienen nada disponible, los que están bajo mínimo, los que **faltarán** para lo pedido
o los negativos; por almacén, familia (con sus subfamilias) y texto. Lo elegido queda en la dirección, y es lo que se imprime en **PDF** o se lleva a una
**hoja de cálculo** (hasta 5.000 renglones). Al pulsar un renglón se abre la ficha del artículo; desde él también se reserva o se consume.

- `GET /inventario/existencias?detalle=Articulo|Almacen|Sitio&cuales=&almacenId=&familiaId=&texto=`, con `/lista.pdf` y `/lista.csv`. `cuales`:
  `ConExistencias`, `Todas`, `SinExistencias`, `SinDisponible`, `Negativas`, `BajoMinimo` o `Faltara`.
- `GET /inventario/disponibilidad/{productoId}`: el desglose de un artículo por almacén y, en `huecos`, por ubicación y lote (`estado`: `Servible`,
  `PocaVida`, `Caducado`, `Retenido` —con el motivo en `retenido`— o `FueraDeVentas`; `apartado`, lo reservado justo de ahí).
- `GET /inventario/prevision/{productoId}`: los documentos abiertos que lo moverán, por fecha, y cuánto irá quedando.

La ficha del artículo que lleva stock tiene la pestaña **Existencias**: sus cifras, el desglose por **almacén, ubicación y lote** con su caducidad y el día
que entró, en el orden en que sale; sus reservas, que se cambian, se entregan o se liberan ahí mismo; **lo que va a entrar y a salir**, documento a documento;
y los movimientos con su almacén, su lote y su documento, traspasos incluidos.

Desde ahí mismo se dan entradas, salidas, ajustes y traspasos (con `inventario.gestionar`). El diálogo es el mismo que el de Stock y enseña lo
que hay de verdad en cada sitio: una salida sale «de donde haya» o del lote y la ubicación que se elija; un ajuste cuenta un sitio
concreto y dice cuánto sobra o falta; un traspaso propone la ubicación habitual del destino y también mueve dentro del almacén.
Lo caducado o con poca vida no sale solo: para darlo de baja se elige su lote.

Lo previsto se ordena por la fecha de cada documento: los pedidos de venta aún no llevan fecha de entrega.

## Niveles de stock por almacén y temporada

La ficha del artículo dice cuánto debe haber en toda la empresa (mínimo, máximo, seguridad y plazo; ver `catalogo.md`). Debajo, en la misma
pestaña **Almacén**, se afina **por almacén o temporada** (`NivelStock`), en la empresa activa:

- **Ámbito**: un almacén, o toda la empresa si se quiere otra cosa que la de la ficha (que es la misma para todas las del grupo).
- **Temporada**: todo el año o de un mes a otro (de noviembre a enero pasa por fin de año). En temporada manda el suyo. Dos niveles del mismo
  almacén no pueden valer en el mismo mes.
- **Cantidades**: mínimo, máximo, seguridad y **punto de pedido**; sin este se calcula con el consumo medio, el plazo y la seguridad. Lo que se repone
  puede ir **en múltiplos** (de 6 en 6, un palé).
- **Origen**: **comprando**, al proveedor que se diga o al habitual, o **con un traspaso** desde otro almacén. Dos almacenes no pueden reponerse
  el uno del otro.

`GET` y `PUT /inventario/niveles-stock/productos/{id}` con `{ niveles: [...] }`: se guarda la lista entera. Se van con el artículo si se elimina, y
un proveedor que esté en alguno no se puede eliminar.

Los usan la pantalla **Reposición**, que propone la compra o el traspaso, y el informe **Niveles de stock** (ver [compras](compras.md)).

## Reservas

Lo reservado sigue en el almacén, pero ya no se puede prometer a otro: el **disponible** es lo que se puede servir menos lo reservado, y nunca es negativo.
Una reserva es **de un pedido de venta** (se hace sola al confirmarlo) o **hecha a mano**, para lo que se diga: una feria, una muestra, un cliente que
vendrá a por ello. Tiene su almacén y, si se quiere, su **ubicación o su lote**, el cliente, unas observaciones, quién la hizo y **hasta qué día** vale.

- **Sin lote ni ubicación** aparta cantidad: sale de lo que toque según el artículo. **Con ellos** aparta justo eso: una salida corriente, otra venta, un
  traspaso o la fabricación gastan antes todo lo demás, y ese lote no se puede reservar dos veces.
- **Vencida** (pasó su día): deja de apartar, pero sigue en la lista hasta que se alarga —si todavía hay mercancía— o se libera. No hace falta ningún proceso
  nocturno: el día se mira al calcular.
- **Sin mercancía** o «faltan N»: el lote se ha roto, se ha bloqueado o ha salido por otro lado. La reserva sigue, y se ve para darle otro.
- **A la de un pedido** se le puede dar un lote o cambiarla de almacén; si solo es una parte, el resto sigue reservado aparte. No puede tener más de lo que
  el pedido reservó. Sale con su **albarán** (o con la factura, si se factura sin él): nunca a mano, que sería sacarla dos veces.
- **La hecha a mano se entrega** entera o en parte, con su documento de **salida de almacén** (motivo «Otro motivo» si no se elige). Anular después ese
  documento devuelve la mercancía, no la reserva.
- **Liberar** la deja disponible para cualquiera. Se pueden liberar varias a la vez (hasta 500): todas o ninguna.
- **Reservar a pedidos pendientes** reparte lo disponible entre los pedidos de clientes sin mercancía, los más antiguos primero, como al recibir una compra.

Se ven en la página **Reservas** (con PDF y hoja de cálculo), en la pestaña Existencias del artículo y en la ficha del lote.

- `GET /inventario/reservas?estado=&productoId=&almacenId=&clienteId=&dePedido=&texto=` → `{ reservas, hayMas }`, hasta 2.000. `estado`: `Pendiente` (las abiertas),
  `Activa`, `Vencida`, `Servida` o `Liberada`. Con `/lista.pdf` y `/lista.csv`.
- `POST /inventario/reservas` `{ productoId, almacenId, cantidad, ubicacionId?, lote?, venceEl?, referencia?, clienteId?, observaciones? }`; sin disponible, `reserva.sin_disponible`.
- `PUT /inventario/reservas/{id}` con lo mismo y `dejarResto`.
- `POST /inventario/reservas/{id}/servir` `{ cantidad?, motivoId?, fecha?, persona?, observaciones? }` → el documento de salida. De un pedido, `reserva.de_pedido`.
- `POST /inventario/reservas/{id}/liberar`, `POST /inventario/reservas/liberar` `{ ids }` y `POST /inventario/reservas/pedidos` → `{ pedidos }`.

Tabla `inventario.reserva_stock` con RLS (migraciones `ReservaStock` y `ReservasCompletas`, que también pone a las de los pedidos su cliente).

### Enganche con el ciclo de venta

Facturación no conoce Inventario: usa el puerto `AlxorCore.Nucleo.Aplicacion.IReservasStock`, que implementa `ServicioReservasStock`, con
`origenTipo = "PedidoVenta"` y `origenId = pedido.Id`.

- **Confirmar** un pedido reserva lo pendiente de servir de sus líneas con artículo (`ReservarParaOrigenAsync`): del almacén del pedido o, si no dice
  ninguno, repartido entre los que más tienen. Si no hay bastante, reserva lo que haya y no falla.
- **Entregar** (albarán) da la salida real (`ServirDeOrigenAsync`): movimiento `Venta`, motivo «Entrega (albarán)» y el número del albarán. Gasta primero las
  reservas con lote o ubicación, luego las demás; lo que falte sale del almacén del albarán aunque deje la existencia en negativo. Si el albarán dice otro
  almacén que la reserva, manda el del albarán. Si una línea dice de qué **lote** sale, sale de ese, y la reserva se gasta igual.
- **Cambiar un albarán** mueve solo la diferencia (`PlanDeCorreccion`): lo que ya no se entrega vuelve al hueco y al lote de donde salió, y lo que se
  añade sale como en una entrega. Cambiar el día corrige la fecha de sus movimientos.
- **Facturar** un pedido sin albarán hace lo mismo con el número de la factura, así que también sale el lote que tuviera reservado. Lo ya entregado no se
  descuenta otra vez, y lo que quede reservado se libera.
- **Cancelar** un pedido libera sus reservas.

Al **recibir una compra**, lo que entra se reserva a los pedidos de venta que lo esperan, del más antiguo al más reciente: Compras llama al puerto
`IAsignacionVentas`, que implementa Facturación.

Cada módulo guarda en su propia unidad de trabajo (consistencia eventual entre módulos).

## Un solo libro de existencias

Inventario es el **único** libro de stock de la empresa. Todo lo que mueve mercancía escribe aquí:

| Origen | Movimiento | Cómo sale / entra |
|---|---|---|
| Ficha del artículo (`/productos/{id}/stock`, stock inicial) | `Entrada` / `Salida` / `Ajuste` | Almacén por defecto. |
| Albarán de venta | `Venta` | El lote elegido o, si no, la reserva de su pedido y luego FEFO; puede dejar negativo, salvo de un lote elegido. |
| Albarán que se cambia o se anula | `Venta` / `DevolucionVenta` | Solo la diferencia, a su hueco y su lote. |
| Factura o ticket | `Venta` | Solo la parte **no entregada** con albarán (`CantidadEntregada` de la línea), FEFO, puede dejar negativo. |
| Anulación de factura / rectificativa a la baja (si la mercancía vuelve) | `DevolucionVenta` | Vuelve a la ubicación y el lote de donde salió: por la referencia de la factura o, si la mercancía salió con albaranes, por la de ellos. |
| Devolución a un proveedor (`devoluciones-compra.md`) | `DevolucionCompra` | Sale de su lote, a su coste de entrada. No se admite sin existencias. Anularla la devuelve a su sitio. |
| Devolución de un cliente (`devoluciones-venta.md`) | `DevolucionVenta` | A la venta, en su lote y su ubicación; a revisar, en la ubicación de devoluciones. Anularla la saca otra vez de donde se dejó. |
| Recepción de compra | `Entrada` | Almacén de la recepción o del pedido; si no hay, el almacén por defecto (solo artículos con control de stock). |
| Movimientos de almacén (`/inventario/...`) | los suyos | Sin negativos: fallan si no hay existencias. |

- **Almacén por defecto** (`AlmacenPorDefecto`): el primer almacén activo de la empresa por código (o
  uno compartido del grupo); si no tiene ninguno se crea «Almacén general», código `GEN-XXXXXX`.
- **Qué lote sale** (`ReglaReparto`): el que antes caduca (FEFO) o el que antes entró (FIFO), según la ficha del artículo; a
  igualdad, el almacén pedido, la fecha de entrada, la ubicación por código y el lote. Lo usan las ventas, el picking, las reservas y
  las fabricaciones. Ver [Lotes y caducidades](lotes-caducidad.md).
- **Lotes caducados**: lo que se sirve a un cliente (factura, ticket, albarán, reserva servida, picking)
  **no sale** de un lote cuya caducidad es anterior a la fecha de salida (el que caduca ese mismo día aún
  sale), ni de uno al que le queden menos días de los que pide la ficha del artículo. Si solo queda stock caducado, la venta no se bloquea: lo que falta sale en negativo de la
  existencia general del almacén y lo caducado sigue a la vista para darlo de baja. Una **merma** o un
  **ajuste** (ficha del artículo) sí sacan primero lo caducado, que suele ser justo lo que se tira. Una
  orden que pide un lote concreto lo saca aunque esté caducado (`OrdenSalida.ExcluirCaducados`).
- **Artículos sin «control de stock»**: las facturas, los tickets y las compras no los mueven. Un albarán sí saca los que
  hayan entrado alguna vez en el almacén, porque la mercancía sale de verdad, y al anularlo vuelven. Lo que nunca entró,
  como un servicio, no se mueve ni queda en negativo.
- **Negativos**: solo una venta o una entrega pueden dejar la existencia en negativo (el documento es la
  verdad y el descuadre queda a la vista). El resto de salidas siguen negándose sin stock.
- **Sin doble salida**: la línea de factura que nace de un pedido lleva `CantidadEntregada` (lo ya
  servido con albarán); la factura solo saca `Cantidad − CantidadEntregada`, y al anularla solo devuelve
  eso. Las líneas de abono (precio negativo) y sin artículo no mueven stock.
- La ficha del artículo lee de aquí su `Stock` (suma de todos los almacenes de la empresa) y su
  histórico (sin traspasos, con el stock resultante tras cada movimiento).

**Migración `UnificarLibroExistencias`** (una vez, al arrancar): los artículos que solo tenían stock en
la ficha (`catalogo.existencia_simple`) pasan al almacén por defecto con su histórico movimiento a
movimiento y, si el histórico no suma la cifra de la ficha, un `Ajuste` de cuadre. Los que tenían stock
en los dos libros conservan el del inventario por almacenes y reciben un `Ajuste` de cantidad 0 con la
cifra que decía la ficha, para revisarlo con un recuento. Es idempotente. La migración de Facturación
`LineaFacturaCantidadEntregada` rellena `CantidadEntregada` en las facturas ya emitidas desde pedidos.

## Recuentos de inventario (anual, por zonas y cíclico)

Página **Recuentos** (`/recuentos`), con ficha propia (`/recuentos/{id}`). Cada uno lleva número por empresa y año (`REC2026/000001`).

1. **Qué se cuenta.** Todo el almacén o una parte: una zona, de una ubicación a otra, familias (con sus subfamilias), artículos sueltos, lo que
   no se ha contado desde un día, o los N artículos que hace más que no se cuentan (el recuento **cíclico**: los nunca contados van primero).
   Las condiciones se suman, y antes de abrirlo `/calcular` dice cuántas líneas salen. Opcionalmente entran los sitios donde ya no queda nada.
2. **La foto.** Se guarda lo que dice el programa de cada artículo · ubicación · lote, en el orden del recorrido del almacén. Puede ser la de un
   **día pasado**: lo que había al acabar ese día. Abrirlo no bloquea nada (quien quiera parar el almacén lo bloquea en su ficha).
3. **Cómo se cuenta.**
   - *A ciegas*: quien cuenta no ve lo que dice el programa ni las diferencias hasta «Terminar recuento» (tampoco en la hoja ni en la API).
   - *Con el almacén trabajando* (solo con foto de hoy): cada línea se compara con lo que hay al anotarla, no con la foto.
4. **Contar.** Con el teclado (Intro baja de línea), con el lector (cada lectura suma; la etiqueta de una ubicación dice dónde se está) o con la
   **hoja impresa**. Solo se mandan las líneas cambiadas: varias personas pueden contar a la vez el mismo recuento, y de cada línea queda quién y
   cuándo. Lo que **aparece** sin estar en la hoja se añade, con su lote y su caducidad.
5. **Revisar.** Al darlo por contado salen las diferencias con lo que valen. Lo que no convence se manda **contar otra vez**, y se guarda el conteo
   anterior. Se imprimen las diferencias y se descargan las líneas.
6. **Regularizar.** Hace una **regularización** (documento `REG`, motivo «Diferencia de inventario») con las líneas que no cuadran, valoradas a su
   coste, con fecha de la foto (o de hoy, con el almacén trabajando). La diferencia se **suma a lo que hay en ese momento**: foto 10, salen 3, se
   cuentan 9 → quedan 6, no 9. Lo no contado se queda como está, salvo que se marque «lo que no se ha contado no está». Si un número de serie
   quedara en dos sitios, no se regulariza y se dice cuál. Si todo cuadra, no hay documento.
7. **Deshacer.** Un recuento sin regularizar se anula sin tocar nada. Uno regularizado se deshace anulando su regularización; el recuento lo indica.

Estados: `Abierto` → `Contado` → `Aplicado`, o `Anulado`. Hasta 10.000 líneas. En un almacén compartido, cada empresa cuenta solo lo suyo.

## Picking por ubicación (FEFO)

El **picking** dice de qué ubicación y lote coger cada unidad para servir una cantidad de un artículo en
un almacén, siguiendo **FEFO** (*First Expired, First Out*): sale antes lo que antes caduca. El plan
reparte la cantidad pedida entre las existencias con stock, ordenadas por **caducidad ascendente** (las
sin caducidad al final) y luego por **ubicación**, y marca la **falta** si no hay bastante. Si la ficha del
artículo pide que salga antes lo que antes entró, ordena por la fecha de entrada (FIFO). Los lotes
**caducados** hoy no entran en el plan: se informan aparte (`Caducado`, unidades en lotes caducados del
almacén) y el error de ejecutar sin stock suficiente lo menciona.

- `GET /inventario/picking/plan` calcula el plan sin tocar el stock (para imprimir la hoja de preparación).
- `POST /inventario/picking` lo ejecuta: genera una **salida** por cada ubicación/lote del plan
  (referencia opcional, p. ej. el pedido). Si el stock no llega, no hace nada y devuelve error.

Así el operario no busca a mano y no se queda mercancía vieja caducando mientras sale la nueva.

## Kardex (cardex) y caducidades

El **kardex** (`/inventario/kardex/{productoId}`) es el extracto de movimientos de un artículo en orden
cronológico: qué ha sido (compra, venta, fabricado, consumo, merma, regularización…), de qué documento sale, quién lo hizo, lo que entra o
sale, a qué coste, y lo que **queda** después en cantidad y en valor. Se puede acotar por **almacén**, **lote** y
rango de fechas; al filtrar por fecha, lo anterior al `desde` se resume en el **saldo inicial** para que
el periodo mostrado cuadre con el stock real. Está en la pestaña **Kardex** de la ficha del artículo, en PDF y para hoja de cálculo.

- El coste es **uno por artículo en toda la empresa**, esté en el almacén que esté: por eso los traspasos solo salen al mirar un almacén o un lote.
- Un movimiento **anulado** no sale, ni él ni el que lo anula.
- Si al comprar a otro precio cambia lo que vale lo que ya había (última compra), se dice aparte como **cambio de valor**.

Las **caducidades** (`/inventario/caducidades?dias=`) listan los lotes con stock que caducan en los
próximos N días (incluidos los ya caducados), con los días que faltan y el stock afectado. La UI del
Inventario muestra un panel de aviso con los más urgentes en rojo.

## Valoración de existencias (A3c1)

`GET /inventario/valoracion?fecha=` valora lo que había en el almacén a una fecha (sin ella, hoy) con el método de la empresa.
Está en «Valoración» del Inventario en la clásica; en React, en Almacén → **Valoración**, con más detalle (ver
[Informes de almacén](#informes-de-almacén-al6b)). La misma valoración la usan la
[regularización de existencias](contabilidad.md#regularización-de-existencias-a3c1) y el coste del material de los proyectos.

- **Estándar**: el precio de compra de la ficha.
- **Última compra**: el coste de la última entrada que lo tenga.
- **PMP**: precio medio ponderado **móvil**. Cada entrada con coste lo recalcula con lo que quedaba en ese momento; las salidas
  no lo cambian.
- **FIFO**: cada entrada es una capa con su coste y las salidas gastan las más antiguas; lo que queda vale lo que suman las capas
  que quedan.

Lo que se **fabrica** entra a lo que cuestan sus componentes más los otros costes que se digan al terminarlo, y lo que sale de **clasificar** una
partida se reparte lo que costó la materia, por cantidad (el destrío encarece lo demás). Lo que entra sin coste (un recuento, una devolución) lo hace al coste que lleva el artículo en ese momento y, si aún
no tiene, al de la ficha. Los traspasos no cuentan: no cambian lo que hay en total. El stock a una fecha es el de hoy menos los
movimientos posteriores. Lo que se vende lleva la fecha de su documento (en una factura, la de la operación), aunque se haga después.

**Cambia los importes** de quien ya valoraba por PMP o FIFO: antes el PMP promediaba todas las compras de la historia, aunque ya no
quedara nada de ellas, y el FIFO valoraba todo el stock al coste de la entrada más antigua. El cálculo es puro y está en
`Dominio/ValoradorExistencias.cs`; las lecturas, en `ValoracionArticulos` (una consulta por tabla, no una por artículo).

## Informes de almacén (AL6b)

En Almacén → **Análisis**, por almacén, familia (con sus subfamilias) y texto, en PDF y para hoja de cálculo. Lo elegido queda en la dirección.

- **Valoración**: lo que valen las existencias hoy o cualquier día anterior, por artículo, por almacén, por ubicación y lote (con lo que costó
  cada lote) o por familia, con lo que pesa cada cosa en el total. Cuenta aparte lo que está en negativo y lo que no tiene coste. Las cuentas
  contables se ven en la [regularización de existencias](contabilidad.md#regularización-de-existencias-a3c1), que no valora lo negativo.
- **Entradas y salidas por periodo**: lo que había, lo que ha entrado (compras, fabricado, otras) y salido (ventas, componentes, consumos, bajas),
  las regularizaciones y lo que queda, en cantidad o en euros. Por familia solo se ven euros: las unidades de distintos artículos no se suman. Los
  traspasos salen al elegir un almacén.
- **Rotación**: cuántas veces al año se renueva cada artículo, para cuántos días hay al ritmo al que sale y cuánto lleva parado; se puede pedir
  solo lo que lleva 30, 90, 180 o 365 días sin salir.
  - Cuenta como salida lo vendido, lo consumido y lo gastado al fabricar (y de un almacén, lo que se lleva a otros); **las mermas no**.
  - La media es la de las existencias de cada día, desde el primero del periodo en que las hubo. Con menos de **15 días contados** no se calcula: lo que
    entró ayer y hoy ha salido daría cientos de vueltas al año.
  - Parado es desde la última salida; si nunca ha salido, desde que entró.

**Lo que está en negativo** (una venta puede dejarlo así) se arregla desde Stock → «En negativo» → **Poner a cero**: prepara una regularización en
borrador por almacén, para revisarla y registrarla. Antes de darlo por aparecido lo descuenta de lo que hay del mismo artículo en otros lotes y
ubicaciones del almacén, empezando por lo que antes caduca. Si ya había un borrador preparado, lo rehace.

Un almacén puede llevar su propia **cuenta de existencias** (pestaña Uso de su ficha): lo que hay en él se regulariza en esa cuenta y no en la de
cada artículo. Solo en la empresa del almacén; las demás que lo usan siguen con las de sus artículos.

| Ruta | Permiso | Qué devuelve |
|---|---|---|
| `GET /inventario/kardex/{productoId}` · `/lista.pdf` · `/lista.csv` | `inventario.leer` (el CSV, además `datos.exportar`) | Kardex valorado |
| `GET /inventario/informes/valoracion?fecha=&detalle=Articulo\|Almacen\|Sitio\|Familia` · `/lista.pdf` · `/lista.csv` | los mismos | Valoración |
| `GET /inventario/informes/movimientos?desde=&hasta=&porFamilia=` · `/lista.pdf?enEuros=` · `/lista.csv` | los mismos | Entradas y salidas |
| `GET /inventario/informes/rotacion?desde=&hasta=&paradosDias=` · `/lista.pdf` · `/lista.csv` | los mismos | Rotación y cobertura |
| `POST /inventario/existencias/negativas/preparar` | `inventario.gestionar` | Borradores que dejan a cero lo negativo |

El cálculo está en `Dominio/ValoradorExistencias.cs` (`LibroValoracion`, un libro que se va anotando) y `Aplicacion/LibroAlmacen.cs`; los informes, en
`AlxorCore.Informes/Aplicacion/InformesDeAlmacen.cs`. El informe «Rotación de stock» de Informes usa el mismo cálculo.

## Consumo interno (A3c2a)

Lo que la empresa gasta de su almacén: papel para la oficina, repuestos para el taller, material para una obra. En React está en
«Stock»: se registra con «Consumo interno» o desde la línea de existencias, y la vista «Consumos internos» los lista por fechas,
con su coste y su destino. En la clásica es un tipo más de «Registrar movimiento», y se listan con «Consumos».

- **Coste**: sin `costeUnitario` se valora con el método de la empresa (`IValoracionArticulos.CosteDeSalidaAsync`); en FIFO, al
  medio de las entradas que gasta. La pantalla lo enseña antes de registrar (`GET /inventario/coste/{id}`). Un coste indicado
  manda, aunque sea cero. Antes, si no se mandaba, el consumo se quedaba a 0 €.
- **Destino**: centro de coste (ha de existir y estar activo) y proyecto (ha de estar abierto). La imputación al proyecto va
  antes de descontar el stock: si no la admite, no se consume nada. Con el permiso de almacén basta para elegirlos
  (`GET /inventario/consumos/destinos`). Sin centro indicado va al que tenga el artículo por defecto, que la pantalla propone;
  `sinCentro` es que no vaya a ninguno. En los informes por centro el consumo es un traspaso: ver
  [Centros de coste](centros-coste.md#informe).
- **Contabilidad**: si el artículo o su familia tienen [cuenta de consumo](catalogo.md#cuentas-contables-por-empresa-a3b), se
  encola su asiento ([Contabilidad · Consumo interno](contabilidad.md#consumo-interno-a3c2a)). El encargo va a la bandeja de
  salida `inventario.mensaje_salida` en la misma transacción que el movimiento.
- **Anular** hace el movimiento contrario, con la fecha de hoy: la mercancía vuelve a su ubicación y lote al coste al que salió,
  se quita del proyecto (que ha de estar abierto) y se deshace su contabilización. Un consumo se anula una sola vez (índice único
  de `anula_movimiento_id`) y el original se conserva.

## Documentos de almacén (AL3)

Lo que entra o sale sin comprarlo ni venderlo, con papel: varias líneas de una vez, un motivo, un número y quién lo hizo. En React,
**Almacén → Entradas y salidas** (`/documentos-almacen`, y cada uno en `/documentos-almacen/{id}`). Los movimientos sueltos de «Stock»
siguen ahí para lo rápido, sin documento.

| Tipo | Número | Qué hace |
|---|---|---|
| Entrada | `ENT2026/000001` | Entra cada línea con su lote, su caducidad y su sitio (si no se dice, el del artículo). Con coste, a ese coste; sin él, al que tenga el artículo, que no cambia. |
| Salida | `SAL…` | Sale de donde toque según el artículo, de un lote o justo de un sitio (`exacta`). Lo caducado o bloqueado solo si se elige. |
| Consumo | `CON…` | Una salida cuyo coste va a un centro o a un proyecto. Hace **un asiento por documento**; los artículos sin cuenta de consumo quedan fuera de él. |
| Regularización | `REG…` | Se dice cuánto hay de verdad y se mueve la diferencia. Cero es una respuesta. |

- **Estados**: en *borrador* no mueve nada, no tiene número y se puede cambiar o eliminar. Al *registrarlo* toma el número siguiente de su
  tipo y año y lo mueve todo, o nada. Al *anularlo* (con motivo) cada cosa vuelve a su sitio y a su lote y el documento conserva su
  número; no se puede si lo que entró ya no está.
- **Una línea, un movimiento**: al registrar, una línea que sale de varios lotes se parte en uno por lote, con lo que valía.
- **Motivos** (`/motivos-almacen`, del grupo): el programa trae once, cada uno con su clase y los documentos en los que vale. Algunos piden
  una explicación en las observaciones. Uno que ya se ha usado no se elimina: se da de baja.
- **Lo caducado**: «Dar de baja lotes caducados» (en la lista y en Caducidades) y «Dar de baja las existencias» (en la ficha del lote) preparan la
  salida con lo que hay en cada almacén (`GET /inventario/documentos/propuesta`). Nada sale hasta registrarla.
- **Impreso** con sitio para firmar. Una salida por merma, caducidad, rotura o robo se titula «Justificante de baja de existencias»: es lo
  que se guarda para acreditarla. Las mermas y las salidas no llevan asiento propio: salen en la
  [variación de existencias](contabilidad.md#regularización-de-existencias-a3c1).
- **Todos los movimientos** (`/movimientos-almacen`): de compras, ventas, fabricación, recuentos y documentos, con quién los hizo y el
  documento del que salen. Los de antes de AL3 no tienen ni lo uno ni lo otro.
- La [valoración](#valoración-de-existencias-a3c1) no cuenta un movimiento anulado ni el que lo deshace, y el [modelo 592](modelo-592.md)
  no toma por fabricado lo que entra como existencias iniciales.

## Traspasos con documento (AL4)

Un [documento](#documentos-de-almacén-al3) más, de tipo **Traspaso** (`TRA2026/000001`), que lleva varios artículos de un almacén a otro. En
React, **Almacén → Traspasos** (`/traspasos`, `/traspasos/{id}`). El traspaso rápido de «Stock» y de la ficha del artículo sigue haciéndose en
el momento y sin papel.

- **En dos pasos** (lo normal, `recepcionAparte`): al **enviarlo** la mercancía sale del origen y pasa al almacén **«En tránsito»** de la
  empresa, que se da de alta solo la primera vez. Sigue siendo stock, con su lote y su valor, pero no se sirve ni está en ninguno de los dos.
  Al **recibirlo** entra en el destino, en la ubicación que se diga o en la del artículo. Se puede recibir en varias veces.
- **En el momento**: sale de uno y entra en el otro a la vez. Dentro del mismo almacén siempre es así, y hay que decir a qué ubicación va.
- **Lo que no llega** se decide línea a línea al recibir: *sigue en camino*, *se da de baja* (con un motivo de los de salidas, al valor con el
  que salió) o *vuelve al origen*. Si llega más de lo enviado no se admite: el resto es una regularización.
- **Quién lo lleva**: transportista del maestro o medios propios, matrícula, bultos y conductor. El peso sale de las fichas.
- **Albarán de traspaso** en PDF, con la dirección y el horario de los dos almacenes, lo que ha llegado y sitio para tres firmas. No lleva
  importes, porque viaja con la mercancía. No sustituye a la [carta de porte](carta-porte.md) si el transporte la necesita.
- **Anularlo**, enviado o recibido, lo devuelve todo al origen, también lo que se dio de baja. No se puede si lo recibido ya se ha gastado.
- De lo que hay en tránsito no se saca con otro documento: se recibe el suyo. El [592](modelo-592.md) y la valoración no ven un traspaso,
  salvo lo que se pierde.
- La **[Reposición](compras.md#api)** prepara un traspaso en borrador por cada pareja de almacenes, cuenta como «en camino» lo
  enviado y no vuelve a proponer lo que ya está preparado.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/inventario/documentos?tipo=&estado=&almacenId=&motivoId=&productoId=&proveedorId=&desde=&hasta=&texto=&sinTraspasos=`, `/lista.pdf`, `/lista.csv` | `inventario.leer` (+ `datos.exportar` en CSV) | Documentos de almacén, hasta 2.000. |
| `POST`, `PUT` | `/inventario/documentos`, `/{id}` | `inventario.gestionar` | Guarda el borrador y, con `registrar`, lo registra. |
| `GET`, `DELETE` | `/inventario/documentos/{id}` | `inventario.leer` / `gestionar` | Lo lee, o elimina un borrador. |
| `POST` | `/inventario/documentos/{id}/registrar`, `/{id}/anular` | `inventario.gestionar` | Registra un borrador o anula lo registrado (`motivo`). |
| `POST` | `/inventario/documentos/{id}/recibir` | `inventario.gestionar` | Lo que llega de un traspaso: `lineas` (`lineaId`, `cantidad`, `ubicacionId`, `falta`), `fecha`, `persona`, `motivoId`. Sin líneas, llega todo. |
| `GET` | `/inventario/documentos/{id}/pdf` | `inventario.leer` | El impreso. |
| `GET` | `/inventario/documentos/propuesta?almacenId=&loteId=` | `inventario.leer` | Lo caducado, o lo que queda de un lote, por almacén. |
| `GET` | `/inventario/movimientos?desde=&hasta=&almacenId=&productoId=&tipo=&usuarioId=&texto=`, `.pdf`, `.csv` | `inventario.leer` (+ `datos.exportar` en CSV) | Todos los movimientos, hasta 2.000. |
| `GET`, `POST`, `PUT`, `DELETE` | `/inventario/motivos`, `/{id}` | `inventario.leer` / `gestionar` | Los motivos. **409** al eliminar uno usado. |
| `GET` | `/inventario/almacenes` | `inventario.leer` | Lista almacenes. |
| `POST` | `/inventario/almacenes` | `inventario.gestionar` | Crea un almacén. **201** |
| `GET` | `/inventario/ubicaciones?almacenId=` | `inventario.leer` | Lista ubicaciones. |
| `POST` | `/inventario/ubicaciones` | `inventario.gestionar` | Crea una ubicación. **201** |
| `GET` | `/inventario/stock/producto/{id}` | `inventario.leer` | Existencias de un artículo por almacén/ubicación. |
| `GET` | `/inventario/stock/almacen/{id}` | `inventario.leer` | Existencias de un almacén. |
| `GET` | `/inventario/movimientos/producto/{id}` | `inventario.leer` | Movimientos de un artículo. |
| `GET` | `/inventario/trazabilidad/{id}?lote=` | `inventario.leer` | Trazabilidad de un lote/serie: dónde está e historial. |
| `POST` | `/inventario/entrada` | `inventario.gestionar` | Entrada de stock, en uno o varios `lotes` o con sus números de serie. |
| `GET` | `/inventario/lotes`, `/inventario/lotes/{id}` | `inventario.leer` | Lista y ficha de los lotes. Ver [Lotes](lotes-caducidad.md). |
| `PUT` | `/inventario/lotes/{id}` | `inventario.gestionar` | Corrige las fechas, el código del proveedor y las observaciones de un lote. |
| `POST` | `/inventario/lotes/bloquear`, `/desbloquear` | `inventario.gestionar` | Cuarentena, bloqueo o retirada de varios lotes. |
| `GET` | `/inventario/lotes/{id}/trazabilidad`, `.pdf`, `.csv` | `inventario.leer` | Del proveedor al cliente, a través de lo fabricado. |
| `POST` | `/inventario/salida` | `inventario.gestionar` | Salida de stock. |
| `POST` | `/inventario/ajuste` | `inventario.gestionar` | Ajuste por recuento. |
| `POST` | `/inventario/traspaso` | `inventario.gestionar` | Traspaso entre almacenes/ubicaciones. |
| `POST` | `/inventario/consumo` | `inventario.gestionar` | Consumo interno, con centro de coste y/o proyecto. Sin `costeUnitario`, al del método de la empresa. |
| `GET` | `/inventario/consumos?desde=&hasta=&centroCosteId=&sinCentro=&proyectoId=&productoId=&almacenId=` | `inventario.leer` | Consumos internos con su coste y su destino. |
| `POST` | `/inventario/consumos/{id}/anular` | `inventario.gestionar` | Anula un consumo. **409** si ya lo estaba o su proyecto está cerrado. |
| `GET` | `/inventario/consumos/destinos` | `inventario.leer` | Centros de coste activos y proyectos abiertos. |
| `GET` | `/inventario/coste/{id}?cantidad=` | `inventario.leer` | Coste de sacar una cantidad con el método de la empresa. |
| `POST` | `/inventario/montaje` | `inventario.gestionar` | Monta un artículo compuesto (consume componentes, produce el compuesto). |
| `GET` | `/inventario/recuentos?almacenId=&estado=&desde=&hasta=` | `inventario.leer` | Lista de recuentos, sin sus líneas. |
| `GET` | `/inventario/recuentos/{id}` | `inventario.leer` | Un recuento con sus líneas. |
| `POST` | `/inventario/recuentos/calcular` | `inventario.gestionar` | Cuántas líneas saldrían con lo elegido. |
| `POST` | `/inventario/recuentos` | `inventario.gestionar` | Abre un recuento. |
| `PUT` | `/inventario/recuentos/{id}/conteo` | `inventario.gestionar` | Anota lo contado en las líneas que se manden (nulo = borrarlo). |
| `POST` · `DELETE` | `/inventario/recuentos/{id}/lineas` · `/lineas/{lineaId}` | `inventario.gestionar` | Añade algo que ha aparecido · lo quita. |
| `POST` | `/inventario/recuentos/{id}/contado` · `/reabrir` | `inventario.gestionar` | Da por terminado el conteo · sigue contando o cuenta otra vez unas líneas. |
| `POST` | `/inventario/recuentos/{id}/aplicar` · `/anular` | `inventario.gestionar` | Regulariza (`SinContarACero`) · lo descarta. |
| `GET` | `/inventario/recuentos/{id}/hoja.pdf?teorico=&pendientes=` · `/diferencias.pdf` | `inventario.leer` | Hoja para contar · lo que no cuadra. |
| `GET` | `/inventario/recuentos/{id}/lineas.csv` | `inventario.leer` + `datos.exportar` | Todas las líneas. |
| `GET` | `/inventario/picking/plan?productoId=&almacenId=&cantidad=` | `inventario.leer` | Plan de picking FEFO (sin tocar el stock). |
| `POST` | `/inventario/picking` | `inventario.gestionar` | Ejecuta el picking FEFO: genera las salidas del plan. |
| `GET` | `/inventario/kardex/{productoId}?almacenId=&lote=&desde=&hasta=` | `inventario.leer` | Kardex (cardex) valorado. Los demás informes, en [Informes de almacén](#informes-de-almacén-al6b). |
| `GET` | `/inventario/valoracion?fecha=` | `inventario.leer` | Existencias valoradas a una fecha con el método de la empresa. |
| `GET` | `/inventario/caducidades?dias=` | `inventario.leer` | Lotes con stock que caducan en los próximos N días (incluye caducados). |
| `GET` | `/inventario/ubicacion-defecto/producto/{id}` | `inventario.leer` | Reglas de ubicación por defecto. |
| `POST` | `/inventario/ubicacion-defecto` | `inventario.gestionar` | Fija la regla (por almacén o proveedor+almacén). |

## Persistencia

- Esquema **`inventario`**: `almacen`, `ubicacion`, `existencia`, `movimiento_inventario`,
  `ubicacion_defecto`, `recuento` + `linea_recuento` (migración `RecuentoInventario`). RLS por empresa.
- Índices únicos: `(empresa, código)` de almacén, `(empresa, almacén, código)` de ubicación.
- `existencia` y `movimiento_inventario` llevan `lote` (texto, opcional); la existencia se indexa por
  `(empresa, producto, almacén, ubicación, lote)`. Migración `LoteEnExistenciaYMovimiento`.
- Cantidades con 3 decimales (`numeric(14,3)`).
- `DocumentosDeAlmacen` (AL3): `motivo_almacen` (RLS por grupo), `documento_almacen` + `linea_documento_almacen` (RLS por empresa), y en
  `movimiento_inventario`, `usuario_id`, `origen_tipo`, `origen_id` y `coste_estimado` (el coste es lo que valía, no lo ha dicho nadie).
- `RecuentosCompletos` (AL6a): número, alcance, cómo se cuenta, quién y su regularización en `recuento`; quién y cuándo, conteo anterior, coste y
  observaciones en `linea_recuento`. Numera los que ya había. Único `(empresa, ejercicio, número)`.
- `CuentaDeAlmacen` (AL6b): `cuenta_existencias` en `almacen`.
- `ConsumoInterno` (A3c2a): `anula_movimiento_id` e `imputacion_id` en `movimiento_inventario`, y la tabla `mensaje_salida` + RLS.

## Tests

- **Unitarios**: aumentar/disminuir existencia (sin negativo), ajuste por recuento y validación de
  almacén/ubicación; **ciclo del recuento** (abrir, contar, diferencia, aplicar solo lo contado, anular).
- **Integración**: entradas/salidas/ajuste y **traspaso entre almacenes** (los saldos cuadran), las
  **reglas de ubicación por defecto** (general por almacén y específica por proveedor), el **recuento
  de inventario** (abrir → contar → aplicar deja el stock cuadrado; anular no lo toca), el **picking
  FEFO** (el plan empieza por el lote que antes caduca; ejecutar descuenta ese lote primero) y el
  **kardex** (saldo acumulado por movimiento; saldo inicial correcto al acotar por fecha).
- **Consumo interno**: `ConsumoMovimientoTests`, `ValoradorExistenciasTests` y `ConsumoInternoEndpointsTests` (coste con cada
  método, listado y filtros, asiento y su reversión, permisos).
- **Documentos de almacén**: `DocumentoAlmacenTests` (estados, numeración, líneas) y `DocumentosAlmacenTests` (cada tipo, anulación, coste,
  asiento por documento, propuesta de baja, motivos, listas e impresos).
- **Recuentos**: `RecuentoTests` (estados, a ciegas, con el almacén en marcha, otra vuelta, correcciones), `RecuentosCompletosTests` (alcance, cíclico,
  día pasado, lo que aparece, series, regularización y su anulación, almacén compartido, impresos), `RecuentoEndpointsTests` y, en React, `recuentos.test.tsx`.
- **Traspasos**: `TraspasosTests` (enviar, recibir en varias veces, pérdidas y devoluciones, cambio de ubicación, números de serie, anular,
  reposición) y `traspasos.test.tsx`.
- **Valoración e informes**: `LibroValoracionTests` (cada método, anulaciones, lotes, días contados), `InformesAlmacenTests` (kardex, valoración a una
  fecha, por lote y por almacén, entradas y salidas, rotación, lo fabricado, la clasificación, los negativos, la cuenta por almacén, permisos) y, en
  React, `informes-almacen.test.tsx`.

## Relación con Compras (futuro)

La recepción de un albarán de compra podrá dar **entrada automática** al almacén, resolviendo la
ubicación por defecto por proveedor+almacén. Requiere que las líneas de compra referencien el
artículo del catálogo (hoy son texto); es la evolución natural de esta base.
