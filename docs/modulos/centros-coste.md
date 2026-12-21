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
- Los [consumos internos](inventario.md#consumo-interno-a3c2a) del almacén también llevan su centro. Los demás módulos leen los
  centros por el puerto `IConsultaCentrosCoste` (Núcleo).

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
| `GET` | `/analitica/presupuestos-centro?ejercicio=` | `informe.leer` | Lista los presupuestos por centro del ejercicio. |
| `PUT` | `/analitica/presupuestos-centro` | `empresa.ajustes` | Fija (o borra, con importe 0) el presupuesto de un centro para un mes. |
| `DELETE` | `/analitica/presupuestos-centro/{id}` | `empresa.ajustes` | Elimina un presupuesto. |
| `GET` | `/analitica/presupuesto-vs-real?ejercicio=` | `informe.leer` | Presupuesto anual vs gasto real por centro, con desviación (€ y %). |

La imputación viaja en el alta del documento: `centroCosteId` en el cuerpo de `POST /gastos` y
`POST /facturas`.

## Control presupuestario

Cada centro de coste puede tener un **presupuesto de gasto mensual** por ejercicio (uno como mucho por
`(empresa, centro, ejercicio, mes)`; importe 0 = sin presupuesto). El informe **presupuesto vs real**
suma el presupuesto anual del centro y lo compara con el **gasto real** imputado (base imponible de los
gastos del año): la **desviación** = real − presupuesto (positiva = por encima de lo presupuestado) en
euros y en porcentaje. El gasto imputado a ningún centro se agrupa en «Sin centro de coste». Es la pieza
de *gestión* del control de costes: no solo cuánto se ha gastado, sino **contra qué objetivo**.

## Interfaz

- **Ajustes → «Centros de coste»**: alta, edición y activación/desactivación de centros.
- **Alta de gasto y de factura**: selector «Centro de coste» (opcional). En el **detalle de factura**
  se muestra el centro imputado.
- **Análisis de gestión → «Resultado por centro de coste»**: tabla de ingresos, gastos y resultado por
  centro del ejercicio seleccionado.
- **Análisis de gestión → «Presupuesto vs real por centro»**: desviación del gasto frente al
  presupuesto (rojo por encima, verde por debajo), con un editor de **presupuesto mensual** por centro.

## Persistencia

- `analitica.centro_coste` — único por `(empresa_id, codigo)` (migración `MigracionInicialAnalitica`).
- `analitica.presupuesto_centro` — único por `(empresa, centro, ejercicio, mes)` (migración
  `PresupuestoCentro`).
- Columna `centro_coste_id` en `gastos.gasto` (`CentroCosteEnGasto`) y en `facturacion.factura`
  (`CentroCosteEnFactura`).

## Objetivos de venta y cumplimiento

El módulo de analítica incluye también la **planificación comercial**: objetivos de venta (base
imponible) por mes de un ejercicio, opcionalmente por comercial, y el **cumplimiento** frente a la venta
real.

- Maestro `ObjetivoVenta` (empresa · ejercicio · mes · comercial opcional · importe). Un `comercial_id`
  nulo es el **objetivo global** de la empresa. Hay como mucho un objetivo por
  `(empresa, ejercicio, mes, comercial)`, garantizado por dos índices únicos **filtrados** (uno para
  `comercial_id IS NULL`, otro para `IS NOT NULL`), porque PostgreSQL trata los NULL como distintos.
- El informe de **cumplimiento** cruza (en el endpoint) los objetivos del ejercicio con las ventas
  reales de Facturación (base imponible de facturas que cuentan, filtradas por comercial si se indica),
  mes a mes, y calcula la desviación y el **% de cumplimiento** (real ÷ objetivo), `null` cuando no hay
  objetivo para ese mes.

| Método | Ruta | Permiso | Descripción |
|---|---|---|---|
| `GET` | `/analitica/objetivos?ejercicio=` | `informe.leer` | Objetivos de venta del ejercicio. |
| `PUT` | `/analitica/objetivos` | `empresa.ajustes` | Fija un objetivo `{ejercicio, mes, comercialId?, importe}`; importe 0 lo elimina. |
| `DELETE` | `/analitica/objetivos/{id}` | `empresa.ajustes` | Elimina un objetivo. **204** |
| `GET` | `/analitica/cumplimiento-ventas?ejercicio=&comercialId=` | `informe.leer` | Objetivo vs venta real por mes. |

En la **interfaz**, el panel *Análisis de gestión → «Objetivos de venta y cumplimiento»* permite fijar
los objetivos de cada mes en línea (con selector de ámbito empresa/comercial) y muestra la venta real,
el % de cumplimiento y una barra de progreso por mes y en el total.

Persistencia: `analitica.objetivo_venta` con RLS multiempresa (migración `ObjetivosVenta`).
