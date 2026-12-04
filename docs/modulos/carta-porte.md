
## Lote / trazabilidad de la mercancía expedida (ampliación agro)

Cada línea de la carta de porte admite un **lote** (`Lote`) opcional: el lote o partida de la
mercancía que se expide. Con él, la carta de porte cierra la trazabilidad **hasta el cliente**
(paso adelante): desde el palé entregado se puede llegar a su lote, su partida y su finca de origen.

- Comando: `LineaCartaPorteComando(..., Lote?)`; DTO: `LineaCartaPorteDto(..., Lote)`.
- Persistencia: columna `lote` en `linea_carta_porte` (migración `LoteEnLineaCartaPorte`).
