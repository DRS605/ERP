# Centros de coste (analítica)

Dimensión analítica propia de la empresa para **imputar ingresos y gastos** a centros (departamentos,
obras, delegaciones, líneas de negocio…) y analizar el **resultado por centro**. Es paralela a la
dimensión «actividad de negocio» ya existente, pero de asignación manual por documento.

## Modelo

- **Maestro** `CentroCoste` (módulo `Analitica`, esquema `analitica`): código corto único por empresa
  (normalizado a mayúsculas), nombre y estado activo. CRUD, multiempresa.
- **Imputación**: `Gasto` y `Factura` ganan un `CentroCosteId` (nullable, se fija al crear el
  documento). Es un dato **analítico, no fiscal**: no interviene en el cálculo de importes ni en el
  registro VeriFactu de la factura. Se guarda como referencia (Guid), sin acoplar los módulos.

## Informe

`GET /analitica/resultado-por-centro?desde=&hasta=` compone, en la capa de API:

- **Ingresos** por centro = base imponible de las facturas emitidas del periodo (las rectificativas,
  con base negativa, restan solas).
- **Gastos** por centro = base imponible de los gastos no anulados del periodo.
- **Resultado** = ingresos − gastos.

Se usa **base imponible** (sin IVA) en ambos lados, porque el IVA no es ni ingreso ni coste. Los
importes no imputados a ningún centro se agrupan en una fila «Sin centro de coste». Los centros sin
movimiento en el periodo no se muestran.

## Endpoints

| Método | Ruta | Permiso | Qué hace |
| --- | --- | --- | --- |
| `GET` | `/centros-coste?soloActivos=` | autenticado | Lista los centros de la empresa. |
| `POST` | `/centros-coste` | `empresa.ajustes` | Crea un centro (código único). |
| `PUT` | `/centros-coste/{id}` | `empresa.ajustes` | Edita código, nombre y estado. |
| `GET` | `/analitica/resultado-por-centro` | `informe.leer` | Resultado por centro en un periodo. |

La imputación viaja en el alta del documento: `centroCosteId` en el cuerpo de `POST /gastos` y
`POST /facturas`.

## Interfaz

- **Ajustes → «Centros de coste»**: alta, edición y activación/desactivación de centros.
- **Alta de gasto y de factura**: selector «Centro de coste» (opcional). En el **detalle de factura**
  se muestra el centro imputado.
- **Análisis de gestión → «Resultado por centro de coste»**: tabla de ingresos, gastos y resultado por
  centro del ejercicio seleccionado.

## Persistencia

- `analitica.centro_coste` — único por `(empresa_id, codigo)` (migración `MigracionInicialAnalitica`).
- Columna `centro_coste_id` en `gastos.gasto` (`CentroCosteEnGasto`) y en `facturacion.factura`
  (`CentroCosteEnFactura`).
