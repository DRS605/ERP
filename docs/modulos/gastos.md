# Módulo Gastos

Registro de **gastos** (facturas recibidas simplificadas). Cada gasto puede enlazarse a un **proveedor** (entidad del módulo Terceros): se guarda su id y una copia de su nombre. También admite proveedor como texto libre para altas rápidas.

## Modelo

`Gasto` { ProveedorTexto (opcional), Concepto, Fecha, BaseImponible, CodigoIva/PorcentajeIva,
CuotaIva (IVA soportado), PorcentajeIrpf/RetencionIrpf, Total, Estado }. Multiempresa (RLS).

Cálculo: `cuota = redondeo(base × IVA%)`, `retención = redondeo(base × IRPF%)`,
`total = base + cuota − retención`.

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/gastos` | permiso `gasto.leer` | Lista de gastos. |
| `GET` | `/gastos/buscar` | permiso `gasto.leer` | Búsqueda paginada: `texto` (concepto/proveedor), `estado`, `desde`/`hasta`, `importeMin`/`importeMax`, `proveedorId`, `pagina`, `tamanoPagina`. |
| `GET` | `/gastos/{id}` | permiso `gasto.leer` | Obtiene un gasto. |
| `POST` | `/gastos` | permiso `gasto.gestionar` | Registra un gasto. **201** |
| `PUT` | `/gastos/{id}` | permiso `gasto.gestionar` | Modifica datos **no contables** (concepto, fecha, proveedor). Los importes no se editan. |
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
  Tesorería): hay que reversar los pagos antes.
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
  (en Contabilidad).
- **Integración**: registrar/listar/obtener y aislamiento por empresa; ciclo modificar → anular →
  eliminar; no se anula un gasto con pagos (**409**); no se elimina un registrado (**409**).
