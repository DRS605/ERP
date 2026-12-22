# Centros de coste (analítica)

Dimensión analítica propia de la empresa para **imputar ingresos y gastos** a centros (departamentos,
obras, delegaciones, líneas de negocio…) y analizar el **resultado por centro**. Es paralela a la
dimensión «actividad de negocio» ya existente. El centro se elige por documento o, si no se elige, sale de los artículos.

## Modelo

- **Maestro** `CentroCoste` (módulo `Analitica`, esquema `analitica`): código corto único por empresa
  (normalizado a mayúsculas), nombre y estado activo. CRUD, multiempresa.
- **Imputación**: `Gasto` y `Factura` ganan un `CentroCosteId` (nullable, se fija al crear el
  documento). Es un dato **analítico, no fiscal**: no interviene en el cálculo de importes ni en el
  registro VeriFactu de la factura. Se guarda como referencia (Guid), sin acoplar los módulos.
- **Centro por defecto** de un artículo o una familia, distinto en cada empresa: se guarda con sus
  [cuentas contables](catalogo.md#cuentas-contables-por-empresa-a3b) y se hereda igual (artículo → plantilla → familia → familia
  madre). Los inactivos se saltan. Ver [Reparto por artículos](#reparto-por-artículos-a3c2b).
- Los [consumos internos](inventario.md#consumo-interno-a3c2a) del almacén también llevan su centro. Los demás módulos leen los
  centros por el puerto `IConsultaCentrosCoste` (Núcleo).

## Reparto por artículos (A3c2b)

Una factura, un ticket o un gasto **sin centro indicado** se reparte entre los centros por defecto de sus artículos
(`RepartoCentros`, Núcleo) y guarda el reparto en `reparto_centros` (jsonb) al emitirse o registrarse. Cambiar después el centro
de un artículo no mueve lo ya hecho.

- Con un centro indicado en el documento, todo va a ese. Un gasto escrito a mano, sin artículos, va al indicado o a ninguno.
- El descuento general o el pronto pago rebajan a cada centro en proporción a lo suyo; el céntimo que sobra va al mayor. Las
  líneas sin artículo o de un artículo sin centro quedan en «Sin centro». Si ningún artículo tiene centro, no hay reparto.
- Una **rectificativa** va al centro de la original; si la original se repartió, se reparte con sus propias líneas.
- Al **facturar un pedido de compra**, el gasto lleva el centro del pedido (antes se perdía) o, sin él, el reparto.
- El centro que elige una persona **ha de existir y estar activo** (`centro_coste.no_valido`, 400) en facturas, gastos, pedidos,
  albaranes, recepciones, consumos y fichas de artículo o familia. Antes, uno inexistente se guardaba y no salía en ningún
  informe. Los documentos que nacen de otro conservan su centro aunque se haya desactivado entretanto.
- `GET /facturas/{id}` y `GET /gastos/{id}` devuelven `centrosCoste`: `[{ centroCosteId, centroCoste, base }]`.

## Informe

`GET /analitica/resultado-por-centro?desde=&hasta=` compone, en la capa de API:

- **Ingresos** por centro = base imponible de las facturas emitidas del periodo (las rectificativas,
  con base negativa, restan solas).
- **Gastos** por centro = base imponible de los gastos no anulados del periodo.
  Una factura o un gasto repartido suma a cada centro su parte.
- **Consumos** por centro = lo consumido del almacén, que es un **traspaso**: el coste sale del centro por defecto que tenía el
  artículo al consumirlo (el que lo cargó al comprarse) y entra en el que consume. Todos los centros juntos suman cero, así que
  el total de la empresa no cambia. Los consumos anulados restan en la fecha en que se anulan.
- **Resultado** = ingresos − gastos − consumos.

Un límite: si la compra llevó otro centro que el del artículo (indicado en el gasto o en el pedido), el traspaso sale igual del
centro del artículo, porque del movimiento de almacén no se sabe con qué factura entró esa mercancía.

Se usa **base imponible** (sin IVA) en ambos lados, porque el IVA no es ni ingreso ni coste. Los
importes no imputados a ningún centro se agrupan en una fila «Sin centro de coste». Los centros sin
movimiento en el periodo no se muestran.

## Endpoints

| Método | Ruta | Permiso | Qué hace |
| --- | --- | --- | --- |
| `GET` | `/centros-coste?soloActivos=` | `contabilidad.leer` | Lista los centros de la empresa. |
| `POST` | `/centros-coste` | `empresa.ajustes` | Crea un centro (código único). |
| `PUT` | `/centros-coste/{id}` | `empresa.ajustes` | Edita código, nombre y estado. |
| `GET` | `/analitica/resultado-por-centro` | `informe.leer` | Resultado por centro en un periodo. |
| `GET` | `/analitica/presupuestos-centro?ejercicio=` | `informe.leer` | Lista los presupuestos por centro del ejercicio. |
| `PUT` | `/analitica/presupuestos-centro` | `empresa.ajustes` | Fija (o borra, con importe 0) el presupuesto de un centro para un mes. |
| `DELETE` | `/analitica/presupuestos-centro/{id}` | `empresa.ajustes` | Elimina un presupuesto. |
| `GET` | `/analitica/presupuesto-vs-real?ejercicio=` | `informe.leer` | Presupuesto anual vs gasto real por centro, con desviación (€ y %). |

La imputación viaja en el alta del documento: `centroCosteId` en el cuerpo de `POST /gastos` y
`POST /facturas`. La del artículo o la familia, en `PUT /productos/{id}/cuentas` y `PUT /familias/{id}/cuentas`.

## Control presupuestario

Cada centro de coste puede tener un **presupuesto de gasto mensual** por ejercicio (uno como mucho por
`(empresa, centro, ejercicio, mes)`; importe 0 = sin presupuesto). El informe **presupuesto vs real**
suma el presupuesto anual del centro y lo compara con el **gasto real** imputado (base imponible de los
gastos del año, más o menos lo que le traspasan los consumos): la **desviación** = real − presupuesto (positiva = por encima de lo presupuestado) en
euros y en porcentaje. El gasto imputado a ningún centro se agrupa en «Sin centro de coste». Es la pieza
de *gestión* del control de costes: no solo cuánto se ha gastado, sino **contra qué objetivo**.

## Interfaz

- **Ajustes → «Centros de coste»**: alta, edición y activación/desactivación de centros.
- **Alta de gasto y de factura**: selector «Centro de coste» (opcional; en la factura, «Según los artículos» si no se elige). El
  **detalle** de la factura y del gasto dice a qué centro va, o cuánto a cada uno. En React solo sale si la empresa tiene centros
  y quien entra puede verlos.
- **Ficha del artículo y de la familia**: «Centro por defecto», con el que hereda y de quién, bajo sus cuentas contables.
- **Consumo interno**: propone el centro del artículo; elegir «Sin centro» es que no vaya a ninguno.
- **Análisis de gestión → «Resultado por centro de coste»**: tabla de ingresos, gastos, consumos (si los
  hay) y resultado por centro del ejercicio seleccionado. En React, «Análisis por centro».
- **Análisis de gestión → «Presupuesto vs real por centro»**: desviación del gasto frente al
  presupuesto (rojo por encima, verde por debajo), con un editor de **presupuesto mensual** por centro.

## Persistencia

- `analitica.centro_coste` — único por `(empresa_id, codigo)` (migración `MigracionInicialAnalitica`).
- `analitica.presupuesto_centro` — único por `(empresa, centro, ejercicio, mes)` (migración
  `PresupuestoCentro`).
- Columna `centro_coste_id` en `gastos.gasto` (`CentroCosteEnGasto`) y en `facturacion.factura`
  (`CentroCosteEnFactura`), y `reparto_centros` (jsonb) en las dos (`RepartoCentros`).
- `catalogo.centro_coste_articulo`, con RLS por empresa y uno como mucho por artículo o familia (`CentroCosteArticulo`).
- `inventario.movimiento_inventario.centro_origen_id`: el centro del que sale lo consumido (`CentroOrigenEnConsumo`).

Tests: `RepartoCentrosTests` y `CentroCosteArticuloEndpointsTests`.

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
