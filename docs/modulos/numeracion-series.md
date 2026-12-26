# Series y numeración (V4d)

Cada documento que se numera lleva una **serie**. La serie dice qué va delante del número, por cuál empieza cada año y quién la usa. Se gestionan en
**Series y numeración** (`/series`, en Impuestos › Configuración y en Ajustes › Empresa).

## Qué se numera

| Documento | Serie de fábrica | Cómo queda | Sin prefijo |
|---|---|---|---|
| Factura, rectificativa, ticket | `FA`, `R`, `T` | `FA2026/000012` | No |
| Presupuesto | `P` | `P2026/000012` | No |
| Pedido y albarán de venta | `PV`, `AV` | `PV2026/00012` | Sí: `12` |
| Devolución y reclamación de cliente | `DV`, `RC` | `DV2026/00012` | No |
| Carta de porte | `CP` | `CP2026/00012` | Sí: `2026/00012` |
| Solicitud de compra | `SC` | `SC2026/00012` | No |
| Petición de oferta | `PO` | `PO2026/00012` | No |
| Pedido y albarán de compra | `PC`, `AC` | `PC2026/00012` | Sí: `12` |
| Recibo de compensación (REAGP), autofactura y la rectificativa de los dos | `RC`, `AF`, `AFR` | `RC2026/000012` | No |
| Registro de facturas de compra | `FC` | `FC2026/00012` | No |
| Cobro y pago | `CB`, `PG` | `CB2026/000012` | No |
| Traspaso y movimiento de tesorería | `MT` | `MT2026/00012` | No |

- Una empresa nueva nace con las veintiuna. `SerieNumeracion.PorDefecto` las crea y `DocumentosDeSerie` es la única lista de qué se numera y cómo.
- Un prefijo se puede repetir en documentos distintos (`RC` lo llevan las reclamaciones y los recibos), pero **no entre facturas, tickets y rectificativas**: se guardan juntos y la ley
  pide series separadas (RD 1619/2012, arts. 6.1.a y 7.1.a).

## Cómo se cuenta

- **Cada serie lleva su cuenta**, y cada año la suya. El número se toma **al guardar el documento**, en su misma transacción: el siguiente al último que haya, con un turno por serie
  (`serie_{documento}_{prefijo}`) para que dos personas a la vez no se lleven el mismo. Si algo falla, el número no se gasta: **no quedan huecos**.
- No hay ningún contador guardado que se pueda descuadrar: manda lo que hay en los documentos. `NumeracionDocumentos.SiguienteNumeroAsync` lo hace igual para todos.
- **Reinicio anual**, o sigue por donde acabó el anterior.
- **Primer número de un año**: para quien viene de otro programa a mitad de año. No puede ser más alto que uno ya usado (`serie.ya_empezada`).
- **Aviso de fechas**: al emitir una factura con una fecha anterior a la última de su serie se avisa, pero no se impide.

## Con qué serie va cada documento

1. La que se **elige** al hacerlo, o la de la **caja** en el mostrador.
2. La del **cliente** o el **proveedor**.
3. La del **centro de coste** de la cabecera.
4. La **general** de la empresa para esos documentos.

- Facturas, rectificativas y tickets miran al cliente **que paga**; presupuestos, pedidos, albaranes, devoluciones y reclamaciones, al que **recibe**. La carta de porte no es de nadie:
  lleva siempre la general.
- Una factura de albaranes de varios centros no es de ninguno. En la facturación en bloque se puede dejar la de cada cliente o poner la misma a todas.
- La que alguien tiene puesta y se da de baja no cuenta: se pasa a la siguiente de la lista.
- Una serie que no existe, de baja o de otros documentos se rechaza (`serie.no_existe`, `serie.de_baja`, `serie.de_otro_documento`). Antes se creaba sola una nueva por una errata.
- «Seleccionable en los documentos» quita del desplegable las que solo son de una caja o de un cliente. El campo **Serie** solo sale cuando hay más de una que elegir.

## La ficha

- **Datos**: qué numera, prefijo, primer número del año, nombre, si es la general, si empieza de nuevo cada año y si se elige. Mientras se escribe se ve cómo será el próximo número.
  Cuando ya ha numerado algo, ni el prefijo ni los documentos cambian (`serie.con_documentos`).
- **Numeración**: año por año, del primero al último, los números que **faltan**, los **repetidos** y los que llevan una **fecha anterior** a la de un número más bajo. Si los que faltan son
  los del principio, un botón dice por cuál se empezó ese año y dejan de contar como huecos.
- **Asignada a**: clientes, proveedores y centros, que se añaden y se quitan ahí mismo, y las cajas y facturas periódicas que la tienen puesta. «Cambiar de serie» los cambia
  todos de una vez.
- **Baja y borrado**: se borra la que no ha numerado nada; la que sí, se da de baja. Ninguna de las dos cosas se puede con la general (`serie.es_la_general`) ni con la que tiene alguien
  (`serie.en_uso`).
- También se elige en la pestaña «Empresa» del cliente y del proveedor, y en la ficha de la caja. La interfaz clásica abre esta misma ficha.

## API

| Método | Ruta | Permiso | Qué hace |
|---|---|---|---|
| GET | `/series` | sesión | Las series con su próximo número, los de este año, los que faltan y a cuántos se les pone |
| GET | `/series/activas` | sesión | Solo documento, prefijo y nombre de las que están en uso: para los desplegables |
| GET | `/series/elegibles?tipo=&terceroId=&centroId=` | sesión | `{ porDefecto, series }` para hacer ese documento |
| GET | `/series/{id}` | sesión | La ficha: `{ serie, asignadas, usos }` |
| GET | `/series/{id}/numeracion` | sesión | El repaso de cada año |
| POST, PUT, DELETE | `/series`, `/series/{id}` | `empresa.ajustes` | Alta (**201**), cambio (basta con lo que cambia) y borrado |
| POST | `/series/{id}/pasar` | `empresa.ajustes` | `{ serieId }`: pone la otra a todos los suyos. Devuelve cuántos |
| GET, POST | `/series/asignaciones` | sesión, `empresa.ajustes` | Las de cada cual. El alta falla si ya tenía una (`serie.asignacion_duplicada`) |
| PUT | `/series/asignaciones` | `empresa.ajustes` | `{ tipoDocumento, ambito, terceroId, prefijo }`: se la pone o se la cambia; vacía, se la quita |
| DELETE | `/series/asignaciones/{id}` | `empresa.ajustes` | Se la quita |

Los documentos aceptan `serie` (el prefijo) al crearse; vacía o sin mandar, la que les toca. Al asignar una serie que no existe, se crea.

## Cómo está hecho

- `Organizacion`: `SerieNumeracion`, `AsignacionSerie`, `DocumentosDeSerie`, `GestionSeries` y `ResolverSerie`. No conoce los documentos: pregunta a cada módulo por `INumerosUsados` (qué
  números hay) y `IUsosDeSerie` (qué cajas o periódicas la tienen).
- `Facturacion`, `Compras` y `Gastos` cumplen `INumerosUsados`, y `Facturacion` y `Tesoreria`, `IUsosDeSerie`.
- **Turnos**: el de la serie se pide después de los de las albaranes, facturas o cajas que se tocan y antes que el de VeriFactu.
- Migraciones: `SeriesConSuCuenta` (Organización), `NumerosPorSerie` (Facturación), `NumerosPorSerieEnCompras` y `NumeroDelDocumentoExpedido` (Gastos).

## Al actualizar

- Los documentos **conservan su número**. Las series se sacan de lo que ya había: las de tickets y rectificativas, que estaban apuntadas como de facturas, pasan a ser de lo que numeran.
- Los pedidos, albaranes y cartas de porte que se numeraban sin nada delante **siguen igual**: su general es una serie sin prefijo. Para ponerles uno, se crea la serie y se marca como general.
- Una serie puesta a alguien para unos documentos que en realidad van en otra se quita: esos pasan a la general.
- Una caja con una serie que es de otros documentos no puede vender hasta que se cambie, y lo dice.

## Decidido

- Los pedidos de compra se numeran por serie, no por proveedor como antes: había varios pedidos «1».
- Un recibo de compensación o una autofactura no se borran: se anulan (`gasto.con_documento_expedido`), para no dejar el hueco.
- Las fechas desordenadas avisan y se listan, pero no impiden emitir.

## Pruebas

- `GestionSeriesTests`, `SerieNumeracionTests` y `AsignacionSerieTests` (unitarias): quién manda, el repaso, el primer número y lo que no se puede borrar.
- `SeriesEndpointsTests` y `AsignacionesSerieEndpointsTests` (integración): cada documento con su serie, varias personas facturando a la vez sin huecos ni repetidos, cajas y separación entre empresas.
- `series.test.tsx` y `condiciones-empresa.test.tsx` (pantallas).
