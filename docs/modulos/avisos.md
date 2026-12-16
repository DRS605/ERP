# Módulo Avisos (mensajes internos)

Mensajería **interna entre usuarios** de una empresa: un usuario envía a otro un aviso corto («mira
este asiento raro», «revisa esta factura»), opcionalmente con una **referencia** al documento, y el
destinatario lo ve dentro de la aplicación (campana con contador y bandeja). Vive en el módulo
**Organización** (reutiliza su persistencia y el aislamiento multiempresa).

## Modelo

Un **aviso** (`Aviso`) pertenece al grupo (holding) y se acota a una **empresa**. Campos:

- **de / para usuario**: remitente y destinatario (ambos miembros de la empresa).
- **asunto** y **mensaje**.
- **prioridad**: `Normal` o `Alta` (los de prioridad alta se marcan como «Importante»).
- **referencia** (opcional): `refTipo` (p. ej. `factura`, `asiento`), `refId`, `refTexto` (texto
  legible) y `refRuta` (la pantalla donde abrirlo). Permite saltar del aviso al documento.
- **lote** / **destino** (opcional): cuando el aviso es parte de un **envío a un rol** (p. ej.
  «Contabilidad»), todas las copias comparten un `loteId` y guardan la etiqueta del destino, para
  agruparlas en «Enviados».
- **hilo** (`hiloId`): la conversación a la que pertenece. El primer aviso usa su propio id como
  raíz; las respuestas heredan el hilo.
- **leído** / **leído en**: estado de lectura del destinatario.

El **destinatario debe ser un usuario activo** de la empresa; enviarlo a quien no lo es se rechaza.
Solo el destinatario puede marcar un aviso como leído.

## Hilos de conversación

Un aviso se puede **responder**, creando una conversación de ida y vuelta entre los dos usuarios. La
respuesta va al **otro participante** (si respondes a algo que recibiste, va a quien te lo envió), se
queda en el **mismo hilo** y **arrastra la referencia** al documento. La bandeja agrupa cada
conversación en una sola entrada (con un contador de mensajes); al abrirla se ve el hilo completo en
forma de **chat** (tus mensajes a un lado, los del otro al otro) con un cuadro para responder, y se
marcan como leídos los mensajes recibidos de ese hilo. Un envío a un rol no es un hilo: cada
destinatario mantiene su propia conversación con el remitente.

## Avisar a un rol entero

Se puede enviar el mismo aviso a **todos los usuarios activos de un rol** (predefinido o a medida; p.
ej. «Contabilidad»). El sistema crea **una copia por destinatario** (así cada uno lo lee y lo marca
por su cuenta), **excluye al propio remitente**, y comparte un lote para que en «Enviados» se muestre
una sola entrada «Para \<rol\> · N». Enviar a un rol sin otros miembros se rechaza.

## Interfaz

- **Campana** en la cabecera con un **contador** de no leídos (se refresca al entrar y cada minuto).
- **Bandeja** desplegable con dos pestañas, **Recibidos** y **Enviados**. Cada aviso muestra quién lo
  envía, el asunto, un extracto, la hora, si es importante y la referencia. Al abrir uno se marca
  como leído y, si tiene referencia, se puede **abrir el documento** asociado. Hay **«Marcar todo
  leído»** y **«Nuevo aviso»**.
- **Avisar desde un documento**: el detalle de **factura** y cada **asiento** del diario tienen un
  botón «Avisar» que abre el redactor con la **referencia ya rellena** (la función `avisoSobre` es
  reutilizable para enchufarla en más pantallas).

## API

Todos los endpoints requieren usuario autenticado con empresa activa (sin permiso específico: la
mensajería interna está disponible para cualquier miembro).

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/avisos?buzon=recibidos\|enviados&soloNoLeidos=` | Bandeja del usuario (con los nombres de remitente/destinatario resueltos). |
| `GET` | `/avisos/no-leidos` | Número de avisos sin leer (para la campana). |
| `POST` | `/avisos` | Envía un aviso a un usuario (`paraUsuarioId`) o a todos los de un rol (`paraRol`), con `asunto`, `mensaje`, `prioridad` y referencia opcional. Un envío a rol devuelve `{ enviados, destino }`. |
| `POST` | `/avisos/{id}/leido` | Marca un aviso como leído (solo su destinatario). |
| `POST` | `/avisos/leidos` | Marca como leídos todos los recibidos. |
| `POST` | `/avisos/{id}/responder` | Responde a un aviso en el mismo hilo (el destinatario es el otro participante). |
| `GET` | `/avisos/hilo/{hiloId}` | Mensajes del hilo en que participa el usuario; marca leídos sus recibidos. |

Los nombres de usuario se resuelven en la capa API (vía `IConsultaUsuarios`); el aviso guarda solo
los identificadores.

## Tests

- **Unitarios** (dominio): validación de asunto/mensaje/usuarios, normalización de la referencia,
  marcar leído idempotente. (Caso de uso): envío validado contra la membresía, bandeja de recibidos y
  contador, marcar leído por el destinatario y prohibido a terceros, marcar todos, enviados.
- **Integración**: ida y vuelta completa (un usuario invita a otro, le envía un aviso con referencia a
  un asiento, el destinatario lo recibe sin leer y lo marca como leído; el contador sube y baja),
  **envío a un rol entero** (invita a dos usuarios con el mismo rol y comprueba que a ambos les llega
  con la misma etiqueta y lote), **hilo de conversación** (un usuario responde y el otro ve el hilo
  completo, con el contador de no leídos subiendo y bajando al abrirlo) y rechazo al enviar a un no
  miembro.
