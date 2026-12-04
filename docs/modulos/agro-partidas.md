# Fincas y partidas de campo (trazabilidad de origen)

Extensión del módulo **Inventario** que añade el **origen agrícola** de la mercancía y lo enlaza con
el lote de almacén, cerrando la trazabilidad **palé/lote → partida → finca**. Multiempresa.

## Conceptos

- **Finca** (`Finca`): parcela de cultivo (origen físico). Código único por empresa, nombre, provincia,
  referencia **SIGPAC** y superficie (ha). Es un maestro.
- **Partida** (`Partida`): una **recolección** concreta de un artículo en una finca (lo que entra del
  campo). Código único por empresa, artículo, finca, cultivo/variedad, fecha de recolección, campaña
  (año) y observaciones.
- **Enlace con el lote**: el `Lote` de inventario lleva un `PartidaId` opcional. Al dar una entrada con
  lote y partida, el lote queda vinculado a su partida, y por tanto a su finca.

## API

- `GET /inventario/fincas` · `POST /inventario/fincas` — maestro de fincas.
- `GET /inventario/partidas` (opcional `?fincaId=`) · `GET /inventario/partidas/{id}` ·
  `POST /inventario/partidas` — partidas de campo. El detalle resuelve el **nombre de la finca**.
- La **entrada** de inventario admite `PartidaId` (y `Origen`): el lote creado hereda la partida.
- La **trazabilidad** del lote (`GET /inventario/trazabilidad/{productoId}?lote=...`) devuelve en su
  ficha el `PartidaId`; desde la partida se llega a la finca (paso atrás completo).

## Reglas

- Código de finca y de partida **únicos por empresa** (alta duplicada → 400).
- Crear una partida con una finca inexistente → 404.
- Campaña válida entre 2000 y 2100; superficie no negativa.
- Permisos: lectura `inventario.leer`; alta `inventario.gestionar`.

## Persistencia

- Tablas `inventario.finca` y `inventario.partida`; columna `partida_id` en `inventario.lote`
  (migración `FincasYPartidas`). Índices únicos por empresa·código.
