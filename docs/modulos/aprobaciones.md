# Módulo Aprobaciones (firmas por importe y segregación de funciones)

Un documento por encima de cierto importe no surte efecto hasta que lo aprueba **otra persona**. Vale para las **solicitudes** y los **pedidos de compra**, las
**facturas de compra** (también las que entran por el buzón y los DUA) y las **facturas de venta**. Quien solicita la aprobación nunca firma.

El módulo es transversal: los demás lo consultan por el puerto `IFlujoAprobaciones` (núcleo) y aplican la decisión con
`IAplicadorResolucionAprobacion`, sin depender de su persistencia.

## Reglas

`ReglaAprobacion` por empresa: documento (`SolicitudCompra`, `Pedido`, `Gasto`, `Factura`, `RemesaPago`), **centro de coste** (vacío = todos), activa y de 1 a 6 **niveles**.
Cada nivel tiene su importe desde, un nombre («Gerencia») y hasta 20 **aprobadores designados**; sin ninguno firma cualquier usuario con
`aprobacion.aprobar`.

- La regla de un centro de coste **prevalece** sobre la general, también si está inactiva: así se exime a un centro.
- Un documento pide, por orden, la firma de **todos los niveles** a los que llega su importe. Con niveles desde 1.000 € y 5.000 €, uno de
  3.000 € pide una firma y uno de 8.000 €, dos.
- Los importes de los niveles van de menor a mayor. Un aprobador designado tiene que ser usuario activo de la empresa con permiso para aprobar.
- Cambiar o eliminar una regla no altera las solicitudes ya abiertas: conservan las firmas que tenían pedidas.

| Método y ruta | Permiso | |
| --- | --- | --- |
| `GET /aprobaciones/reglas` | — | Reglas de la empresa. |
| `PUT /aprobaciones/reglas` | `aprobacion.configurar` | Alta o cambio de la de un documento y centro: `{tipoDocumento, centroCosteId?, activa, niveles:[{desde, nombre?, aprobadores?}]}`. Con `umbralImporte` en vez de `niveles`, una sola firma abierta. |
| `DELETE /aprobaciones/reglas/{id}` | `aprobacion.configurar` | |
| `GET /aprobaciones/aprobadores` | — | Usuarios que pueden aprobar. |
| `GET /aprobaciones/requiere?tipoDocumento&importe&centroCosteId` | — | Si ese documento la necesita. |

## Solicitudes

La abre el propio documento al confirmarse o registrarse; **no se puede abrir una a mano**. (Hasta C7a sí: una solicitud manual con un
importe bajo que apuntara a un documento pendiente de verdad lo liberaba al aprobarla.)

Estados: `Pendiente → Aprobada | Rechazada | Anulada`. Queda **anulada** cuando el documento cambia o se cancela antes de resolverla; si el
cambio también la necesita, se abre otra. Corregir solo las notas de una factura de compra conserva las firmas dadas.

Quién firma un nivel:

1. Sus aprobadores designados o, si no tiene, cualquiera con permiso. **Nunca el solicitante** (409 `aprobacion.segregacion`).
2. Si ninguno de los designados puede (están de baja, han perdido el permiso o son el solicitante), cualquier otro con permiso: el
   documento no se queda parado.
3. Un designado en varios niveles firma **una vez** y vale para todos los suyos. Dos niveles abiertos piden dos personas distintas cuando las hay
   (409 `aprobacion.ya_firmada`).
4. El **sustituto** de un aprobador, entre las fechas de la sustitución. Queda escrito en nombre de quién firma.

Rechazar exige un motivo y lo decide cualquiera de los que firmarían el nivel pendiente. Aprobar admite un comentario.

**Aprobado que no puede seguir.** La decisión se guarda antes de aplicarla al documento. Si este no puede continuar (el cliente está de baja, el
periodo se ha cerrado…), la solicitud queda aprobada **con incidencia**, con el motivo: se corrige y se **reintenta**, o se **descarta** el documento.

**Avisos internos** (`IAvisosDeAprobacion`, con enlace a la solicitud): a quienes les toca firmar, cada vez que se abre un nivel; y al solicitante,
cuando se concede, se deniega o hay una incidencia.

| Método y ruta | |
| --- | --- |
| `GET /aprobaciones/solicitudes?estado&tipo&texto&desde&hasta&porFirmar&mias` | Las últimas 1.000. `porFirmar`: las que esperan la firma de quien consulta. Sin permiso para aprobar ni configurar, solo las propias. |
| `GET /aprobaciones/solicitudes/{id}` | Con sus firmas y `puedoResolver`. |
| `GET /aprobaciones/solicitudes/{id}/factura` | La factura de venta pendiente entera, con sus líneas y sus importes: todavía no existe como factura. |
| `GET /aprobaciones/documento?tipo&id` | Las de un documento, para su ficha. |
| `POST …/{id}/aprobar` `{comentario?}`, `…/rechazar` `{motivo}` | Permiso `aprobacion.aprobar`. |
| `POST …/{id}/reintentar`, `…/descartar` | Las que tienen incidencia. |

## Sustituciones

Quién firma por un aprobador entre dos fechas (incluidas). Cada aprobador registra la suya; quien configura las aprobaciones, la de cualquiera.
Dos del mismo aprobador no se solapan. `GET`, `POST /aprobaciones/sustituciones` `{usuarioId?, sustitutoId, desde, hasta}` y `DELETE …/{id}`.

## Qué pasa con cada documento

- **Remesa de pagos** (`RemesaPago`). Se compara su total al generarla. Hasta que se aprueba, su fichero no se descarga ni se presenta; rechazada, queda anulada y sus vencimientos, libres.
- **Solicitud de compra** (`SolicitudCompra`). Se compara su total estimado sin impuestos al enviarla. Aprobada, se puede pedir; rechazada, el solicitante la
  corrige y la vuelve a enviar. Sin regla que la alcance, la aprueba quien gestiona las compras ([ver](compras.md#solicitudes-de-compra-c7b)).
- **Pedido de compra** (`Pedido`). El control está en la **confirmación**: queda `PendienteAprobacion` y no se recibe ni se factura. Aprobado,
  `Confirmado`; rechazado, `Cancelado`. Se compara su base imponible en euros.
- **Factura de compra** (`Gasto`). Se compara su total. Se registra `PendienteAprobacion`: ni se paga ni se contabiliza. Aprobada, pasa a registrada y se contabiliza;
  rechazada, queda anulada. Igual las del buzón y los DUA.
- **Factura de venta** (`Factura`). Es inmutable al emitirse, así que el control va **antes**: se guarda el comando en `SolicitudFacturaPendiente` y al
  aprobarla (se compara su total) se emite con su número, su registro VERI\*FACTU, su asiento y su cartera. Rechazada, no se emite nada.
- Los documentos que crea el sistema sin usuario (facturas periódicas, reposición automática) no pasan por el control. Los pagos, en Tesorería.

## Pantallas

- **Aprobaciones** (Inicio): «Pendientes de mi firma», «Todas» y «Solicitadas por mí», con filtros y aprobación de varias a la vez; la que falla no
  impide las demás. Cada solicitud se abre con sus firmas; la factura de venta, con sus líneas.
- **Reglas de aprobación** (Configuración › Empresa) y **Sustituciones**, desde la lista.
- La ficha del pedido, de la factura de compra y del DUA dice qué firma falta y permite darla a quien le corresponde; la pestaña **Aprobación**
  guarda quién firmó, cuándo y con qué comentario.

## Persistencia

Esquema `aprobaciones`, con RLS por empresa: `regla_aprobacion` (única por empresa, documento y centro; niveles en `jsonb`),
`solicitud_aprobacion` (firmas en `jsonb`) y `sustitucion_aprobador`. La migración `AprobacionesPorNiveles` convierte cada regla en una de un
nivel abierto, deja en las solicitudes resueltas la firma de quien las resolvió y elimina las reglas de documentos sin control («Pago», «Presupuesto»).

## Tests

- `AlxorCore.Aprobaciones.Tests`: niveles, orden, designados, sustitutos, segregación, firma única, incidencias.
- `AprobacionesEndpointsTests`: reglas, solicitud manual inexistente, niveles con sus avisos, regla de un centro y rechazo, sustitución, visibilidad
  sin permiso, factura que no se puede emitir, y corrección de notas.
- `AprobacionGastosEndpointsTests`, `AprobacionPedidosEndpointsTests`, `AprobacionFacturasEndpointsTests`, `AprobacionRecepcionEndpointsTests`: cada documento.
- React: `aprobaciones.test.tsx`.
