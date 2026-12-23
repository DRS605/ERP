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
- **Se sirve a los clientes desde aquí**: sin marcar (un taller, un almacén de materia prima) lo que hay cuenta en las existencias, pero ni
  se ofrece ni se reserva para vender.
- **Ubicación de entrada**: adonde va lo que llega sin ubicación y sin una habitual en su artículo o su familia.
- **Centro de coste**: se propone en lo que se consume en él si el artículo no tiene el suyo. Solo en la empresa del almacén.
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

Se ponen en la ficha del artículo y en la de la familia, pestaña **Almacén**, sección «Dónde se guarda»: la del artículo enseña
además lo que hereda y de qué familia. Se guarda la lista entera: `GET` y `PUT /inventario/ubicaciones-defecto/productos/{id}` y
`/familias/{id}`, con `{ reglas: [{ almacenId, ubicacionId, proveedorId }] }`. La ubicación tiene que ser del almacén
(`ubicacion_defecto.otro_almacen`) y no puede haber dos para el mismo almacén y proveedor (`ubicacion_defecto.repetida`; también
lo impide la base de datos). No impiden eliminar un artículo o una familia sin usar: se van con él.

## Existencias del artículo

La ficha del artículo que lleva stock tiene la pestaña **Existencias**: cuánto hay en la empresa, cuánto está en reservas, cuánto no
se puede servir y cuánto queda; el desglose por **almacén, ubicación y lote** con su caducidad y el día que entró, en el orden en que sale;
las reservas vivas con su pedido; y los movimientos con su almacén, su lote y su documento, traspasos incluidos.

Desde ahí mismo se dan entradas, salidas, ajustes y traspasos (con `inventario.gestionar`). El diálogo es el mismo que el de Stock y enseña lo
que hay de verdad en cada sitio: una salida sale «de donde haya» o del lote y la ubicación que se elija; un ajuste cuenta un sitio
concreto y dice cuánto sobra o falta; un traspaso propone la ubicación habitual del destino y también mueve dentro del almacén.
Lo caducado o con poca vida no sale solo: para darlo de baja se elige su lote.

`GET /inventario/disponibilidad/{productoId}` da ese desglose en `huecos` (`estado`: `Servible`, `PocaVida`, `Caducado`, `Retenido`
—con el motivo en `retenido`— o `FueraDeVentas`).

## Niveles de stock por almacén y temporada

La ficha del artículo dice cuánto debe haber en toda la empresa (mínimo, máximo, seguridad y plazo; ver `catalogo.md`). Debajo, en la misma
pestaña **Almacén**, se afina **por almacén o temporada** (`NivelStock`), en la empresa activa:

- **Dónde**: un almacén, o toda la empresa si se quiere otra cosa que la de la ficha (que es la misma para todas las del grupo).
- **Cuándo**: todo el año o de un mes a otro (de noviembre a enero pasa por fin de año). En temporada manda el suyo. Dos niveles del mismo
  almacén no pueden valer en el mismo mes.
- **Cuánto**: mínimo, máximo, seguridad y **punto de pedido**; sin este se calcula con el consumo medio, el plazo y la seguridad. Lo que se repone
  puede ir **en múltiplos** (de 6 en 6, un palé).
- **Cómo**: **comprando**, al proveedor que se diga o al habitual, o **con un traspaso** desde otro almacén. Dos almacenes no pueden reponerse
  el uno del otro.

`GET` y `PUT /inventario/niveles-stock/productos/{id}` con `{ niveles: [...] }`: se guarda la lista entera. Se van con el artículo si se elimina, y
un proveedor que esté en alguno no se puede eliminar.

Los usan la pantalla **Reposición**, que propone la compra o el traspaso, y el informe **Niveles de stock** (ver [compras](compras.md)).

## Reservas de stock (disponible vs físico)

Las reservas evitan comprometer dos veces el mismo stock. Se modelan como un **libro mayor**
independiente (`ReservaStock`): cada reserva (normalmente por un pedido de venta) resta del
**disponible** mientras está `Activa`. El **disponible** de un artículo en un almacén es el stock
**físico menos las reservas activas**; nunca es negativo.

- `GET /inventario/disponibilidad/{productoId}` → físico, reservado y disponible, total y por almacén.
- `POST /inventario/reservas` `{ productoId, almacenId, cantidad, origenTipo?, origenId?, referencia? }`
  reserva si hay disponible suficiente (`reserva.sin_disponible` si no).
- `GET /inventario/reservas?estado=&productoId=` lista las reservas.
- `POST /inventario/reservas/{id}/liberar` cancela la reserva (el stock vuelve a estar disponible).
- `POST /inventario/reservas/{id}/servir` marca la reserva **servida** y genera la **salida** de stock
  (picking).

El reservado por almacén se calcula con `GROUP BY` sobre las reservas activas. Tabla `reserva_stock`
con RLS (migración `ReservaStock`). En la interfaz, el panel «Disponibilidad y reservas».

### Enganche con el ciclo de venta

Para no acoplar Facturación con Inventario, el enganche usa un **puerto** en el núcleo,
`AlxorCore.Nucleo.Aplicacion.IReservasStock`, que Inventario implementa (`ServicioReservasStock`)
y se inyecta por DI:

- `ReservarParaOrigenAsync(empresaId, origenTipo, origenId, referencia, lineas)` — reserva
  (best-effort) las líneas de un documento. Reparte cada artículo entre almacenes por **disponible**
  (de mayor a menor); si no hay disponible suficiente, reserva lo que haya y no falla.
- `LiberarPorOrigenAsync(empresaId, origenTipo, origenId)` — libera todas las reservas activas del
  documento.

Además, `ServirDeOrigenAsync(empresaId, origenTipo, origenId, lineas)` da la **salida real** de stock
de lo entregado: consume las reservas vivas del documento (desde los almacenes reservados, FIFO por
antigüedad) con `ReservaStock.Consumir` —que admite entregas **parciales**— y, si se entrega más de lo
reservado, descuenta el resto del disponible del artículo. Registra los movimientos de salida.

El ciclo de venta lo usa con `origenTipo = "PedidoVenta"` y `origenId = pedido.Id`:

- **Confirmar** un pedido → reserva el pendiente de servir de las líneas **con artículo**
  (las líneas de servicio sin `productoId` se ignoran). La referencia de la reserva es el número
  completo del pedido.
- **Entregar** (albarán) → **salida real** de lo entregado (movimiento `Venta`, motivo «Entrega
  (albarán)», referencia el número del albarán) y consumo de la reserva. Primero sale de lo reservado
  (su almacén, ubicación y lote si la reserva los fija; si no, el que toque entre todos los huecos del almacén);
  lo que falte sale del almacén del albarán aunque deje la existencia en negativo. Entregar reservado no
  cambia el disponible (baja físico y reservado a la vez).
- **Cancelar** un pedido → libera sus reservas.
- **Facturar** un pedido → libera cualquier reserva viva restante (p. ej. si se factura sin haber
  entregado todo). La salida de existencias ya la dio el albarán, así que no se descuenta dos veces.

Cada módulo guarda en su propia unidad de trabajo (consistencia eventual entre módulos).

Al **recibir un encargo de compra** (módulo Compras), el stock recién entrado se reserva a los pedidos de
venta que lo originaron: Compras llama al puerto `IAsignacionVentas` (que implementa Facturación), el cual
reserva el nuevo disponible a la demanda pendiente sin cubrir, de pedido más antiguo a más reciente. Para
saber cuánto le falta a cada pedido usa `IReservasStock.ReservadoActivoPorOrigenAsync` (reservado activo
por documento) frente a su pendiente de servir.

## Un solo libro de existencias

Inventario es el **único** libro de stock de la empresa. Todo lo que mueve mercancía escribe aquí:

| Origen | Movimiento | Cómo sale / entra |
|---|---|---|
| Ficha del artículo (`/productos/{id}/stock`, stock inicial) | `Entrada` / `Salida` / `Ajuste` | Almacén por defecto. |
| Albarán de venta (entregar pedido) | `Venta` | Reserva y luego FEFO; puede dejar negativo. |
| Factura o ticket | `Venta` | Solo la parte **no entregada** con albarán (`CantidadEntregada` de la línea), FEFO, puede dejar negativo. |
| Anulación de factura / rectificativa a la baja | `DevolucionVenta` | Vuelve a la ubicación y el lote de donde salió: por la referencia de la factura o, si la mercancía salió con albaranes, por la de ellos. |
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

## Recuento de inventario (inventario físico / cíclico)

Además del ajuste suelto (`/inventario/ajuste`, una línea), existe el **recuento**: una hoja de conteo
sobre un almacén con su ciclo de vida.

1. **Abrir** toma una **foto** del stock teórico de cada existencia del almacén (artículo · ubicación ·
   lote). Mientras el recuento está abierto **no bloquea la operativa**: el stock sigue moviéndose y la
   diferencia se mide siempre contra esa foto. La hoja muestra junto a la foto el **stock de ahora**
   (`StockActual`) cuando ha cambiado, para que se vea lo movido mientras se cuenta.
2. **Contar** anota la cantidad física de cada línea; la diferencia (contada − teórico) se calcula sola.
3. **Aplicar** suma a cada existencia contada su diferencia (contado − foto) sobre el stock **de ese
   momento** y registra un movimiento de **Ajuste** por esa diferencia (referencia `Recuento <fecha>`).
   Así lo que entró o salió después de abrir el recuento se respeta: foto 10, salen 3, se cuentan 9 →
   queda 6, no 9. Las líneas sin contar se dan por buenas. El recuento queda **Aplicado** (inmutable).
4. **Anular** descarta un recuento abierto sin tocar el stock.

Estados: `Abierto` → `Aplicado` o `Anulado`. Solo un recuento abierto admite conteos, aplicación o
anulación.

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
cronológico con el **saldo acumulado** que deja cada uno. Se puede acotar por **almacén**, **lote** y
rango de fechas; al filtrar por fecha, lo anterior al `desde` se resume en el **saldo inicial** para que
el periodo mostrado cuadre con el stock real. Es el informe de referencia para auditar cómo ha llegado un
artículo a su stock actual.

Las **caducidades** (`/inventario/caducidades?dias=`) listan los lotes con stock que caducan en los
próximos N días (incluidos los ya caducados), con los días que faltan y el stock afectado. La UI del
Inventario muestra un panel de aviso con los más urgentes en rojo.

## Valoración de existencias (A3c1)

`GET /inventario/valoracion?fecha=` valora lo que había en el almacén a una fecha (sin ella, hoy) con el método de la empresa.
Está en «Caducidades y valoración» en React y en «Valoración» del Inventario en la clásica. La misma valoración la usan la
[regularización de existencias](contabilidad.md#regularización-de-existencias-a3c1) y el coste del material de los proyectos.

- **Estándar**: el precio de compra de la ficha.
- **Última compra**: el coste de la última entrada que lo tenga.
- **PMP**: precio medio ponderado **móvil**. Cada entrada con coste lo recalcula con lo que quedaba en ese momento; las salidas
  no lo cambian.
- **FIFO**: cada entrada es una capa con su coste y las salidas gastan las más antiguas; lo que queda vale lo que suman las capas
  que quedan.

Lo que entra sin coste (un recuento, una devolución, un montaje) lo hace al coste que lleva el artículo en ese momento y, si aún
no tiene, al de la ficha. Los traspasos no cuentan: no cambian lo que hay en total. El stock a una fecha es el de hoy menos los
movimientos posteriores. Lo que se vende lleva la fecha de su documento (en una factura, la de la operación), aunque se haga después.

**Cambia los importes** de quien ya valoraba por PMP o FIFO: antes el PMP promediaba todas las compras de la historia, aunque ya no
quedara nada de ellas, y el FIFO valoraba todo el stock al coste de la entrada más antigua. El cálculo es puro y está en
`Dominio/ValoradorExistencias.cs`; las lecturas, en `ValoracionArticulos` (una consulta por tabla, no una por artículo).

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
- **Lo caducado**: «Dar de baja lo caducado» (en la lista y en Caducidades) y «Dar de baja lo que queda» (en la ficha del lote) preparan la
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
| `GET` | `/inventario/recuentos?almacenId=` | `inventario.leer` | Lista recuentos de inventario. |
| `GET` | `/inventario/recuentos/{id}` | `inventario.leer` | Detalle de un recuento con líneas. |
| `POST` | `/inventario/recuentos` | `inventario.gestionar` | Abre un recuento (foto del stock de un almacén). |
| `PUT` | `/inventario/recuentos/{id}/conteo` | `inventario.gestionar` | Registra cantidades contadas. |
| `POST` | `/inventario/recuentos/{id}/aplicar` | `inventario.gestionar` | Aplica las diferencias al stock. |
| `POST` | `/inventario/recuentos/{id}/anular` | `inventario.gestionar` | Anula un recuento abierto. |
| `GET` | `/inventario/picking/plan?productoId=&almacenId=&cantidad=` | `inventario.leer` | Plan de picking FEFO (sin tocar el stock). |
| `POST` | `/inventario/picking` | `inventario.gestionar` | Ejecuta el picking FEFO: genera las salidas del plan. |
| `GET` | `/inventario/kardex/{productoId}?almacenId=&lote=&desde=&hasta=` | `inventario.leer` | Kardex (cardex): movimientos con saldo acumulado. |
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
- **Traspasos**: `TraspasosTests` (enviar, recibir en varias veces, pérdidas y devoluciones, cambio de ubicación, números de serie, anular,
  reposición) y `traspasos.test.tsx`.

## Relación con Compras (futuro)

La recepción de un albarán de compra podrá dar **entrada automática** al almacén, resolviendo la
ubicación por defecto por proveedor+almacén. Requiere que las líneas de compra referencien el
artículo del catálogo (hoy son texto); es la evolución natural de esta base.
