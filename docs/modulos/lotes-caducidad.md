# Módulo Lotes y caducidades (trazabilidad alimentaria)

Extensión del módulo **Inventario** que convierte el **lote** en una entidad propia con **caducidad**
y **origen**, y añade los servicios que un ERP agroalimentario necesita para cumplir la trazabilidad
(Reg. UE 178/2002, «paso atrás / paso adelante»), avisar de caducidades y aplicar **FEFO**. Multiempresa.

## Conceptos

- **Lote** (`Lote`): ficha maestra de un lote de un artículo. Identidad lógica: empresa · artículo ·
  **código de lote**. Guarda:
  - `Caducidad` (fecha de caducidad o de consumo preferente; opcional, los artículos que no caducan la dejan vacía).
  - `Origen` (proveedor, documento o partida de campo de la que procede → **paso atrás**).
  - `FechaAlta` (primera entrada del lote).
  - El código coincide con el `Lote` de las existencias y movimientos del módulo Inventario.

## Cómo se alimenta

- En cada **entrada** de inventario que trae `Lote`, se **da de alta la ficha del lote** (o se completa
  su caducidad/origen si ya existía). Una reentrada **sin** esos datos no borra los que ya se conocían.
- La entrada admite ahora `Caducidad` y `Origen` en el comando (`MovimientoComando`).

## Servicios

- **Aviso de caducidades** (`GestionLotes.CaducidadesAsync`): lotes **con stock** que caducan en los
  próximos *N* días (incluye los ya caducados). Devuelve días que faltan (negativo si vencido) y stock.
  - `GET /inventario/caducidades?dias=30`
- **FEFO** (*First Expired, First Out*) (`GestionLotes.FefoAsync`): lotes con stock de un artículo
  ordenados por caducidad ascendente (los sin caducidad, al final). El **primero** es el que debe salir.
  Los ya caducados van **marcados** (`Caducado`) y **al final**: no se sirven (las ventas y el picking
  se los saltan; ver *Inventario › Libro único de existencias*).
  - `GET /inventario/fefo/{productoId}?almacenId=...`
- **Trazabilidad enriquecida** (`TrazabilidadLote.ConsultarAsync`): además de existencias e historial,
  devuelve la **ficha del lote** (`Detalle`: caducidad, origen, fecha de alta). Con el historial de
  movimientos (entradas = paso atrás, salidas = paso adelante) se cubre la trazabilidad completa.
  - `GET /inventario/trazabilidad/{productoId}?lote=...`

## Reglas

- Solo cuentan para caducidades/FEFO los lotes con **stock > 0**.
- El orden FEFO es estable: caducidad asc · sin caducidad al final · código de lote; los caducados, después de todo.
- Un lote está caducado cuando su caducidad es **anterior** a la fecha de salida (el que caduca hoy aún sale).
- Permisos: lectura `inventario.leer`; alta por entrada `inventario.gestionar`.

## Persistencia

- Tabla `inventario.lote` (migración `LotesConCaducidad`). Índices: único por
  empresa · artículo · código; e índice por empresa · caducidad para los avisos.
