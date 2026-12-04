# Clasificación / calibrado de partidas de campo

Extensión agro del módulo **Inventario**. Toma una **partida de campo** (materia bruta recibida) y la
reparte en **categorías comerciales / calibres**, dejando la **merma** (destrío). Conserva la
trazabilidad: cada categoría resultante hereda la **partida de origen** (y por tanto su finca).

Replica, en limpio, el paso de Hispatec «recepción → partida → clasificación»: sin clasificar, la
mercancía de campo no se puede vender ni facturar como producto comercial.

## Qué hace

Una clasificación, en una sola operación atómica:

1. **Consume** la materia bruta del origen (salida de stock del artículo de campo).
2. **Da de alta** cada categoría comercial (entrada de stock del artículo destino), con su lote
   (por defecto, el código de la partida) **enlazado a la partida de origen**.
3. Calcula la **merma** = cantidad de origen − suma de las salidas (lo que no sale a ninguna categoría).

## API

- `POST /inventario/clasificaciones` — body: `partidaId`, `productoOrigenId`, `almacenId`,
  `cantidadOrigen`, `loteOrigen?`, `fecha?`, y `salidas` (lista de
  `{ productoDestinoId, cantidad, categoria?, loteDestino?, almacenDestinoId? }`).
- `GET /inventario/clasificaciones/partida/{partidaId}` — historial de clasificaciones de una partida.

## Reglas

- La cantidad de origen debe ser > 0 y debe haber stock suficiente de la materia bruta.
- Al menos una salida; cada salida con cantidad > 0.
- La **suma de las salidas no puede superar** la materia bruta (la diferencia es merma).
- La partida debe existir (si no → 404).
- Permisos: clasificar `inventario.gestionar`; consultar `inventario.leer`.

## Persistencia

- Tablas `inventario.clasificacion` y `inventario.linea_clasificacion` (migración `Clasificacion`).
  La clasificación registra origen, cantidad, merma y fecha; cada línea, la categoría, cantidad y lote
  de destino. Los movimientos de stock (salida del bruto + entradas de categorías) quedan en el
  historial de inventario, y los lotes de destino apuntan a la partida (trazabilidad completa).
