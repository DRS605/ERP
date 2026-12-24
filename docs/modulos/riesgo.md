# Riesgo de clientes y proveedores

Cada cliente tiene un **límite de riesgo** (crédito) con el historial de sus cambios, **avales** que lo
respaldan y un **riesgo** calculado con todo lo que debe y lo que tiene pedido. La empresa decide qué
suma al riesgo y qué hacer al superarlo: **avisar**, **bloquear** (salvo que lo fuerce quien tiene
permiso) o **cobrar al contado**. El control salta al **confirmar un pedido** y al **emitir una factura**.
El proveedor conserva su límite simple, que avisa al registrar un gasto.

## Límite de riesgo del cliente (T3c)

- `Cliente.LimiteRiesgo` (`decimal?`): vacío o 0 = sin límite. Por ahora es del grupo; el límite por
  empresa llega con las condiciones por empresa (T6).
- Cada cambio queda en el **historial** (`CambioLimiteRiesgo`): fecha, límite anterior y nuevo, motivo
  (hasta 200 caracteres) y quién lo hizo (nombre o email del token). No se edita ni se borra. Poner el
  mismo límite no anota nada.
- Se cambia con `PUT /clientes/{id}/limite-riesgo` (`{ limite, motivo }`) o desde la ficha
  (`LimiteRiesgo` y `MotivoCambioLimite` en `DatosCliente`). En el alta el motivo por defecto es «Alta del
  cliente»; en la importación CSV, «Importación de clientes» (columnas `límite de riesgo`, `límite riesgo`,
  `límite de crédito` o `límite crédito`).
- Validaciones: no negativo (`cliente.limite_riesgo_negativo`), no desmesurado
  (`cliente.limite_riesgo_excesivo`), motivo corto (`cliente.motivo_limite_largo`).
- **Permiso `riesgo.gestionar`** («Cambiar límites de riesgo y avales»): lo tienen Propietario y Usuario;
  un rol a medida puede no tenerlo. Sin él, el cambio de límite (también desde la ficha, el alta o la
  importación) se rechaza con 403 `riesgo.sin_permiso`; editar el resto de la ficha sigue permitido y
  dejar el mismo límite no cuenta como cambio.
- Al migrar, cada cliente que ya tenía límite recibe una entrada de historial «Límite que ya tenía la
  ficha», con la fecha de su última modificación.

## Avales

- `AvalCliente`: entidad (obligatoria, hasta 120), importe (> 0), referencia (hasta 60), fecha de inicio
  y de vencimiento (opcionales, inicio ≤ vencimiento) y notas (hasta 500). Como mucho 20 por cliente.
- **Vigente** entre su inicio y su vencimiento, ambos incluidos. `AvalVigente(fecha)` suma los vigentes.
- `PUT /clientes/{id}/avales` (`{ avales: [...] }`) sustituye todos: si uno no es válido no cambia
  ninguno, y el error dice cuál («Aval 2: …»). Pide `riesgo.gestionar`.
- Los avales son informativos: el control compara el riesgo con el límite. El riesgo que no cubren los
  avales vigentes se muestra como **descubierto** (`max(0, riesgo − aval vigente)`).

## Qué forma el riesgo

Lo calcula `CalculoRiesgoClientes` (Tesorería), todo con IVA:

| Concepto | De dónde sale |
|---|---|
| **Vencido** | Facturas emitidas con vencimientos pasados sin cobrar. Lo cobrado se reparte entre los vencimientos por orden (`CarteraMultiplazo`), así que una factura a varios plazos puede estar vencida en parte. |
| **Por vencer** | El resto de lo pendiente de las facturas emitidas. |
| **Abonos sin compensar** | Rectificativas con pendiente negativo: lo que se le debe al cliente resta. |
| **Cartera inicial** | Partidas de apertura de cobro aún pendientes. |
| **Servido sin facturar** | Lo que queda por facturar de cada albarán, a su precio, salga o no de un pedido. |
| **Pedido sin servir** | Lo confirmado y aún no entregado. |

- Lo servido sale de los albaranes y lo que falta por servir, del pedido: por línea, precio con su descuento ×
  cantidad pendiente; los cargos porcentuales se reparten en ambos y los fijos aún no facturados van a lo
  pendiente. Un albarán cerrado sin factura ya no suma, y una línea sin precio cuenta cero hasta que se le ponga. El IVA se aplica por tipo
  (`CalculoPendienteFacturar`).
- Lo servido sin facturar y lo pedido sin servir **se ven siempre**, pero **solo suman si la empresa lo
  decide** (`Empresa.RiesgoIncluyeServidoSinFacturar` y `RiesgoIncluyePedidosSinServir`, ambos activos por
  defecto).
- Lo que recibe un cliente y **paga otro** suma al riesgo del que paga (ver «Se entrega a uno y se factura a otro» en `ventas.md`). En su desglose, cada pedido y albarán dice a quién se
  entregó, y al confirmar un pedido, hacer un albarán directo o facturar se mira el límite de quien paga.
- El riesgo nunca es negativo. Estado frente al límite: **Sin límite**, **Holgado**, **Cerca del límite**
  (desde el 80 %) o **Superado**.
- Quedan para Tesorería: efectos descontados, anticipos y el límite de la aseguradora de crédito.

## Control al vender

`ControlRiesgoVenta` (Facturación) compara **riesgo + importe de la venta** con el límite:

- **Confirmar un pedido**: el importe es lo que el pedido deja pendiente de facturar.
- **Emitir una factura**: el total de la factura. Si viene de un pedido, ese pedido sale del cálculo
  para no contarlo dos veces.
- Entregar con albarán no cambia el riesgo (el pedido ya contaba), así que no se comprueba.

Según `Empresa.ControlRiesgo`:

- **Aviso**: se vende y la respuesta trae `avisoRiesgo` con el cálculo («riesgo actual + este pedido =
  total»).
- **Bloqueo**: 409 `riesgo.superado`. Quien tiene **`riesgo.forzar`** («Vender por encima del límite de
  riesgo», solo Propietario por defecto) puede repetir la petición con la cabecera
  **`X-Forzar-Riesgo: true`**: se vende y el aviso dice que se forzó. Sin el permiso, la cabecera no
  sirve.
- **Forzar contado**: la factura se emite con un único vencimiento en la fecha de emisión; al confirmar
  un pedido solo se avisa de que su factura se cobrará al contado.

En la factura la comprobación se hace antes de numerar, así que un bloqueo no deja huecos.

## API

| Método | Ruta | Permiso | Qué hace |
|---|---|---|---|
| `GET` | `/clientes/{id}/riesgo` | `cliente.leer` | Riesgo con desglose, disponible, % consumido, descubierto, estado, facturas, partidas, pedidos, avales e historial. |
| `GET` | `/clientes/riesgos` | `cliente.leer` | Clientes con límite o algo pendiente, del más comprometido al menos, con totales. Cada uno lleva también lo que aún no ha vencido, abonos, cartera inicial, lo servido y lo pedido, y los días de su vencido más antiguo. |
| `GET` | `/informes/riesgo-clientes` · `/pdf` · `/csv` | `informe.leer` (CSV: `datos.exportar`) | Informe de riesgo con filtros, agrupación y orden (T7e2b); ver abajo. |
| `GET` | `/clientes/{id}/credito` | `cliente.leer` | Límite, avales (con vigencia) e historial. |
| `PUT` | `/clientes/{id}/limite-riesgo` | `cliente.gestionar` + `riesgo.gestionar` | Cambia el límite con su motivo. |
| `PUT` | `/clientes/{id}/avales` | `cliente.gestionar` + `riesgo.gestionar` | Sustituye los avales. |
| `PUT` | `/empresas/actual/control-riesgo` | `empresa.ajustes` | `controlRiesgo` y, opcionales, `incluirServidoSinFacturar` e `incluirPedidosSinServir`. |

`POST /pedidos-venta/{id}/confirmar`, `POST /pedidos-venta/{id}/facturar` y `POST /facturas` devuelven
`avisoRiesgo` cuando procede y aceptan `X-Forzar-Riesgo`.

## Pantallas (React)

- **Ficha del cliente**, pestaña **Riesgo**: límite (con el motivo cuando cambia), cifras (riesgo,
  disponible, vencido, sin cubrir por avales), barra de consumo con su estado, desglose (marcando lo que
  la empresa no suma) y documentos pendientes. Pestaña **Avales**: editor de avales y el historial del
  límite. Sin `riesgo.gestionar`, ambos se ven pero no se tocan. Se guardan con el «Guardar» de la ficha.
- **Lista de clientes**: columna Riesgo (riesgo / límite) y aviso si está cerca o lo supera.
- **Ficha del cliente**, pestaña **Situación** (T7e2a): el riesgo junto a lo demás abierto con el cliente
  (pedidos, albaranes sin facturar, presupuestos, bloqueos y ventas del año) y su impreso en PDF; ver
  «Ficha de situación» en `terceros.md`.
- **Riesgo de clientes** (T7e2b), en Ventas → Análisis, Tesorería → Análisis e Informes → Terceros: el informe
  de abajo con sus filtros, cifras (clientes, riesgo, vencido, superados, con bloqueo o aviso), la tabla agrupada
  con subtotales y total, «Imprimir» y «Exportar CSV». El comercial y la zona van bajo el nombre de cada cliente;
  pulsarlo abre su ficha en la pestaña Situación. En la interfaz clásica, panel **Riesgo de clientes** en
  Análisis de gestión → Cobros y pagos, con los filtros principales, el impreso y el CSV.
- **Empresa**, sección **Riesgo de clientes**: política al superar el límite (con lo que hace cada una) y
  las dos casillas de qué suma al riesgo.
- **Pedidos y facturas**: si la venta se bloquea, un diálogo explica el cálculo y, a quien tiene
  `riesgo.forzar`, le ofrece «Continuar con la venta»; los avisos quedan a la vista hasta pulsar «Entendido».

## Informe de riesgo de clientes (T7e2b)

`ConsultarInformeRiesgoClientes` (`AlxorCore.Informes/Aplicacion/InformeRiesgoClientes.cs`) parte del riesgo de
todos los clientes (`CalculoRiesgoClientes.TodosAsync`: los que tienen límite o algo pendiente, también los de
baja) y le añade la ficha del cliente (código, población, comercial, zona, tipo, activo) y su bloqueo de ventas
vigente (ámbito venta o todo; si hay bloqueo y aviso, manda el bloqueo).

- **Filtros** (`FiltroInformeRiesgo`): comercial, zona y tipo, cada uno con «sin asignar» (`sin`); estados
  (superado, cerca del límite, holgado, sin límite); solo con vencido, solo con límite, solo con bloqueo o aviso;
  riesgo mínimo; vencido de N días o más; y las bajas, que por defecto no salen.
- **Orden** dentro de cada grupo: consumo del límite (por defecto: superados primero, luego el % consumido y el
  riesgo), riesgo, importe vencido, días de vencido, nombre o código (los códigos numéricos como números).
- **Agrupación** por comercial, zona, tipo (sin distinguir mayúsculas) o estado, con subtotales por grupo; los
  «sin comercial / zona / tipo» van al final y los estados de más a menos urgente. Sin agrupar hay un único grupo.
- **Totales**: clientes, límites (solo los que lo tienen), avales, vencido, por vencer, servido sin facturar, pedido
  sin servir, riesgo, sin cubrir por avales, superados, cerca del límite, con vencido y con bloqueo o aviso.
- **Impreso** (`ImpresoInformeRiesgo.Pdf`): A4 apaisado con la plantilla de la empresa, «A dd/mm/aaaa» y los filtros
  en el subtítulo, cabecera y subtotal de cada grupo, días de vencido, consumo y estado con su bloqueo. Las columnas
  de lo servido y lo pedido llevan «*» cuando la empresa no los suma al riesgo.
- **CSV** (`ImpresoInformeRiesgo.Csv`): 24 columnas con todo el desglose (abonos, cartera inicial, avales, sin
  cubrir, motivo del bloqueo), separado por «;», con coma decimal y BOM UTF-8 para que la hoja de cálculo lo abra
  bien. Archivos `riesgo-clientes-aaaammdd.pdf/.csv`.
- Los filtros no válidos se rechazan con su código: `informe.comercial_invalido`, `informe.zona_invalida`,
  `informe.estado_invalido`, `informe.agrupacion_invalida`, `informe.orden_invalido`, `informe.minimo_invalido`.

## Proveedores

`Proveedor.LimiteRiesgo` avisa al registrar un gasto si `pendiente de pago + gasto > límite` (en gastos,
«forzar contado» se comporta como aviso). Su historial y el resto de su ficha de compra van en T5. La
pestaña **Situación** del proveedor (T7e2a) muestra ese pendiente de pago frente al límite, con el mismo
estado (holgado, cerca del límite, superado) que el riesgo de los clientes.

## Persistencia

- `terceros.cliente_limite_riesgo` (historial) y `terceros.cliente_aval`, colgadas del cliente
  (migración `ClienteCreditoRiesgo`, con el relleno del historial).
- `organizacion.empresa.riesgo_incluye_servido_sin_facturar` y `riesgo_incluye_pedidos_sin_servir`
  (migración `EmpresaAlcanceRiesgo`, activos por defecto).
- El cálculo lee facturas, cobros y vencimientos en bloque (sin una consulta por factura).

## Tests

- Informe de riesgo (T7e2b): unitarios `InformeRiesgoClientesTests` (13: filtros, órdenes, agrupaciones con
  subtotales, totales, impreso agrupado y sin agrupar, CSV); integración `InformeRiesgoClientesEndpointsTests`
  (12: escenario con comercial, zona, tipo, aviso de ventas y baja; filtros, agrupación, rechazos, PDF, CSV con
  BOM y permisos); React `riesgo-clientes.test.tsx` (9).

- Unitarios: `CreditoClienteTests` (historial, sin límite, validaciones, avales vigentes, todo o nada),
  `RiesgoPedidoVentaTests` (pendiente de facturar por estados, entregas, facturación y cargos; política
  de aviso, bloqueo, forzado y contado; exclusión del pedido), `SituacionRiesgoTests` (estado y umbral).
- Integración: `RiesgoClienteEndpointsTests` (historial y avales, permisos, desglose y alcance por
  empresa, lista, bloqueo y forzado al confirmar, factura desde pedido sin doble cómputo, importación del
  límite), además de `RiesgoEndpointsTests`, `RiesgoForzarContadoTests` y `CarteraInicialEndpointsTests`.
- React: `riesgo-cliente.test.tsx` (ficha, lista, permisos, alta, diálogo de bloqueo y forzado, aviso,
  empresa) y `api.test.ts` (código de error y cabeceras).
