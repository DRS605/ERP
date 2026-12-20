# Módulo Gastos

Registro de **gastos** (facturas recibidas simplificadas). Cada gasto puede enlazarse a un **proveedor** (entidad del módulo Terceros): se guarda su id y una copia de su nombre. También admite proveedor como texto libre para altas rápidas.

## Modelo

`Gasto` { ProveedorTexto (opcional), Concepto, Fecha, BaseImponible, CodigoIva/PorcentajeIva,
CuotaIva (IVA soportado), PorcentajeIrpf/RetencionIrpf, Total, Estado, NumeroFacturaProveedor,
ProveedorNif, ClaveRetencion, FormaPagoId, FechaVencimiento, Vencimientos[] }. Multiempresa (RLS).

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

Una factura con varios tipos de IVA se registra como un gasto por tipo, todos con el mismo nº, NIF
y fecha: el SII los agrupa en un registro. El **concepto** ya no lleva el nº de la factura (la
recepción de facturas lo pone como «Factura de {proveedor}» y el pedido de compra como «Compra a
{proveedor}»); la **referencia contable** del documento pendiente es `Fra. {nº} · {concepto}`,
recortada a 80 caracteres para que un concepto largo no impida contabilizar el gasto.

Cálculo: `cuota = redondeo(base × IVA%)`, `retención = redondeo(base × IRPF%)`,
`total = base + cuota − retención`.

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

**Compatibilidad.** La migración `VencimientosGasto` pone a los gastos ya registrados un plazo único por
el total en su fecha (como los trataba la previsión) y `fecha_vencimiento = fecha`.

## Pago y contabilización con las condiciones del proveedor (T6c2b)

- **Cómo se le paga.** Las transferencias SEPA y el confirming pagan el gasto a la cuenta que fijan las
  condiciones del proveedor en la empresa (o a su predeterminada para pagos) y solo desde su banco propio
  si tiene uno fijado. Un gasto **anulado** o **pendiente de aprobación** no entra en ninguna remesa de
  pago, y tampoco el de un proveedor con los pagos bloqueados. La lista de lo que se puede pagar es
  `GET /tesoreria/pagos/pendientes`; ver [Ficheros bancarios](ficheros-bancarios.md).
- **Con qué cuenta se asienta.** El gasto lleva al pendiente de contabilizar la **cuenta de gasto** de
  las condiciones del proveedor (también cuando se aprueba más tarde), que manda sobre las reglas y se da
  de alta en el plan si hace falta; ver
  [Contabilidad · Cuenta de gasto del proveedor](contabilidad.md#cuenta-de-gasto-del-proveedor-t6c2b).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/gastos` | permiso `gasto.leer` | Lista de gastos. |
| `GET` | `/gastos/buscar` | permiso `gasto.leer` | Búsqueda paginada: `texto` (concepto, proveedor, nº de factura o NIF), `estado`, `desde`/`hasta`, `importeMin`/`importeMax`, `proveedorId`, `pagina`, `tamanoPagina`. |
| `GET` | `/gastos/{id}` | permiso `gasto.leer` | Obtiene un gasto. |
| `POST` | `/gastos` | permiso `gasto.gestionar` | Registra un gasto. **201** |
| `PUT` | `/gastos/{id}` | permiso `gasto.gestionar` | Modifica datos **no contables** (concepto, fecha, proveedor, nº y NIF de la factura, clave de retención, forma de pago). **Parcial**: lo que no se envía se conserva. Los importes no se editan. Recalcula los plazos si cambian la fecha, el proveedor o la forma. |
| `POST` | `/gastos/{id}/anular` | permiso `gasto.gestionar` | Anula el gasto y **revierte su contabilización**. **409** si tiene pagos. |
| `DELETE` | `/gastos/{id}` | permiso `gasto.gestionar` | Elimina un gasto anulado o pendiente de aprobación (sin pagos). **204** |

### Ciclo de vida y reversión contable

- **Modificar** solo cambia datos sin efecto contable; para cambiar importes se anula y se vuelve a
  registrar (así la contabilización no queda descuadrada).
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

Esquema **`gastos`**, tabla `gasto` (RLS por empresa) con `forma_pago_id` y `fecha_vencimiento`, y
tabla `vencimiento_gasto` (`gasto_id` con borrado en cascada e índice). Repositorio con escritura
(`IRepositorioGastos`) y consultas (`IConsultaGastos`), que usan Tesorería e Informes. Las vistas
(`GastoDto`) llevan `formaPagoId`, `fechaVencimiento` y `vencimientos`.

## Tests

- **Unitarios**: cálculo de IVA soportado y retención, validaciones, anulación; modificación de datos
  no contables (y guarda de que no se modifica un anulado); contrasiento con debe/haber invertidos
  (en Contabilidad). `GastoFacturaProveedorTests`: nº y NIF normalizados, longitudes, clave G01 por
  defecto, sin retención no hay clave, clave inexistente rechazada, referencia contable.
- **Integración**: registrar/listar/obtener y aislamiento por empresa; ciclo modificar → anular →
  eliminar; no se anula un gasto con pagos (**409**); no se elimina un registrado (**409**).
  `FacturaProveedorEnGastoTests`: el NIF de la ficha manda; el PUT parcial conserva nº, NIF y
  proveedor; nº demasiado largo → 400; recepción, pedido de compra e importación llevan el nº al
  gasto; un concepto de 160 caracteres llega a la cola de contabilización.

- **Vencimientos (T6c2a)**: `GastoVencimientosTests` (9: plazos que suman el total, días de pago,
  contado, regenerar, reparto de lo pagado, vista sin plazos) y `PlazosPagoTests` en Organización (8);
  integración `VencimientosGastoTests` (10: forma habitual, condiciones de la empresa, días sin forma,
  contado, forma inexistente, «ya pagada», modificar fecha/forma/concepto, cambio de proveedor, cartera
  de pago y previsión).

## Interfaz

Alta y edición del gasto con **Nº de la factura del proveedor**, **NIF del proveedor** (bloqueado si
lo da la ficha) y **Clave de retención** (si hay IRPF). Al elegir un proveedor de ficha se precargan
su NIF, su IRPF y su clave. La lista enseña «Fra. {nº}» bajo el concepto y el NIF bajo el proveedor,
y se puede buscar por ambos.

**Forma de pago y vencimientos (T6c2a).**
- **React (Gastos).**
  - Columna «Vence» (primer plazo y «N plazos»).
  - En el alta, «Forma de pago»: la opción vacía dice cómo vencerá («La del proveedor (Transferencia 30
    días, días de pago 5 y 20)», «A 45 días», «Al contado»), leyendo las condiciones del proveedor en la
    empresa. Solo se ofrecen las formas activas.
  - El detalle enseña la forma y la tabla de plazos.
  - La edición permite cambiar la forma, con la nota de que se recalculan los plazos.
- **Clásica.** Columna «Vence» en Gastos y en Pagos (en Pagos, el primer plazo pendiente, en rojo si ha
  vencido, ordenado por él); «Editar gasto» enseña los plazos y cambia la forma de pago.
