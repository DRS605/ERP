# Módulo Gastos

Registro de **gastos** (facturas recibidas simplificadas). Cada gasto puede enlazarse a un **proveedor** (entidad del módulo Terceros): se guarda su id y una copia de su nombre. También admite proveedor como texto libre para altas rápidas.

## Modelo

`Gasto` { ProveedorTexto (opcional), Concepto, Fecha, BaseImponible, CodigoIva/PorcentajeIva,
CuotaIva (IVA soportado), PorcentajeIrpf/RetencionIrpf, Total, Estado, NumeroFacturaProveedor,
ProveedorNif, ClaveRetencion }. Multiempresa (RLS).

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

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/gastos` | permiso `gasto.leer` | Lista de gastos. |
| `GET` | `/gastos/buscar` | permiso `gasto.leer` | Búsqueda paginada: `texto` (concepto, proveedor, nº de factura o NIF), `estado`, `desde`/`hasta`, `importeMin`/`importeMax`, `proveedorId`, `pagina`, `tamanoPagina`. |
| `GET` | `/gastos/{id}` | permiso `gasto.leer` | Obtiene un gasto. |
| `POST` | `/gastos` | permiso `gasto.gestionar` | Registra un gasto. **201** |
| `PUT` | `/gastos/{id}` | permiso `gasto.gestionar` | Modifica datos **no contables** (concepto, fecha, proveedor, nº y NIF de la factura, clave de retención). **Parcial**: lo que no se envía se conserva. Los importes no se editan. |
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

Esquema **`gastos`**, tabla `gasto` (RLS por empresa). Repositorio con escritura
(`IRepositorioGastos`) y consultas (`IConsultaGastos`), que usarán Tesorería e Informes.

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

## Interfaz

Alta y edición del gasto con **Nº de la factura del proveedor**, **NIF del proveedor** (bloqueado si
lo da la ficha) y **Clave de retención** (si hay IRPF). Al elegir un proveedor de ficha se precargan
su NIF, su IRPF y su clave. La lista enseña «Fra. {nº}» bajo el concepto y el NIF bajo el proveedor,
y se puede buscar por ambos.
