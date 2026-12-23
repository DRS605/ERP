# Importación de arranque por Excel o CSV

Carga rápida de datos iniciales al implantar ALXOR Core (o migrar desde otro programa), leyendo
ficheros **.xlsx** sin dependencias externas (lector propio basado en ZIP + XML, `LectorExcel`) o **CSV**, también los que guarda
Excel en español, que no van en UTF-8 (`LectorFichero`, el mismo para las facturas de proveedor y los precios). Cada
importación admite **previsualizar** (valida y cuenta sin aplicar) antes de guardar.

## Qué se importa

| Tipo | Endpoint | Columnas | Efecto |
|---|---|---|---|
| **Saldos** | `POST /importar/saldos` | `cuenta`, `debe`, `haber` | Crea el **asiento de apertura** (1 de enero del ejercicio). Debe cuadrar (Σ debe = Σ haber). |
| **Cartera** | `POST /importar/cartera` | `sentido` (cobro/pago), `concepto`, `importe`, `fecha` | Crea **previsiones** de tesorería (ingreso/gasto) para poblar la previsión y el aging. |
| **Stock** | `POST /importar/stock` | `referencia` (o `ean` / `código de barras`), `cantidad` | **Ajusta** las existencias del artículo al valor contado. Con el código de una caja, entran las unidades que contiene; varias filas del mismo artículo se suman. Si el artículo va por lotes, hace falta la columna `lote` (una fila por lote) y se admite `caducidad`. |

Los artículos se importan en su propia página, con todos los datos de su ficha (`catalogo.md`, A8b).

Cuerpo: `{ contenidoBase64, previsualizar }`. Respuesta: `{ total, correctas, errores, aplicado,
mensajes[] }`.

## Decisiones de diseño

- La **cartera** no re-crea facturas fiscales (eso rompería la numeración/VeriFactu): se modela como
  previsiones de tesorería, suficiente para arrancar la previsión y el seguimiento de vencimientos.
- El **stock** se fija con un movimiento de tipo *Ajuste* (recuento), no una entrada, para reflejar
  las existencias iniciales exactas. Solo aplica a artículos con control de stock.
- Fechas: se aceptan como número de serie de Excel o como texto (`yyyy-MM-dd`, `dd/MM/yyyy`).
- La cabecera se normaliza (minúsculas, sin acentos) y admite alias por columna. Los acentos se
  quitan con `Nucleo.Comun.TextoPlano`, no con la normalización Unicode: con `InvariantGlobalization`
  esta no los quitaba y las columnas con tilde («Código postal», «Población») se perdían. Lo mismo vale
  para la importación CSV de clientes, proveedores y artículos.

## UI

**Ajustes → Importación de arranque (Excel o CSV)**: un botón por tipo; se elige el fichero, se
previsualiza (resumen + avisos) y se confirma antes de aplicar.

## Tests

- **Integración** (`ImportacionExcelEndpointsTests`): saldos como asiento de apertura (y rechazo si
  descuadra); cartera como previsiones de ingreso/gasto; existencias iniciales ajustando el stock.
  Se construye un `.xlsx` mínimo (celdas inline) en la propia prueba.
