# Reclamaciones de clientes

Lo que un cliente dice que no está bien se apunta en **Ventas › Reclamaciones** (`/reclamaciones`): qué reclama, de qué documento, quién lo lleva, qué se le contesta y con qué se le compensa. Cada una lleva su
número (`RC2026/00001`). No hace falta que devuelva nada: si lo trae de vuelta, la reclamación se compensa con una **devolución** (ver `devoluciones-venta.md`).

## Apuntarla

Se busca por el **cliente** o por el **número del albarán, la factura o el ticket**, o con el botón **Reclamación** de la ficha del albarán y de la factura. Sale lo que se ha llevado, agrupado por documento, con lo que
ya hubiera reclamado de cada cosa.

| Dato | Si no se dice |
|---|---|
| Cuánto reclama de cada línea y por qué importe | El importe es lo que valen esas unidades, con sus descuentos y sin IVA |
| Lote | Si salió de uno solo, es ese |
| Motivo de una línea | El de toda la reclamación |
| Contestar antes del | La fecha más los días de **Días para contestar una reclamación** de la empresa: 15. Con 0 no se pone plazo |
| Quién la lleva | Nadie. A quien se le asigna le llega un aviso |

También puede ser **en general**, sin nada que se haya llevado: entonces solo se contesta. No se reclama más de lo que se llevó, y una reclamación es de un cliente, de un pagador y de una moneda.

## En qué está

| Estado | Qué quiere decir |
|---|---|
| Abierta | Apuntada, sin contestar |
| En estudio | Alguien la está mirando |
| Por compensar | Se le ha dado la razón y falta abonarle, reponerle o hacer la devolución |
| Cerrada | Contestada y compensada del todo, o cerrada sin compensar lo que faltaba, diciendo por qué |
| No aceptada | Se le ha dicho que no |
| Anulada | Se apuntó por error |

Se puede volver a abrir mientras no se le haya compensado nada. Si pasa el día de contestar y no se ha contestado, sale **Fuera de plazo**.

## Contestarla

**Contestar** pide si se le da la razón, el texto de la respuesta y, línea a línea, cómo se compensa. Propone lo que diga el motivo. Se puede reconocer menos de lo que reclama, y entonces queda **aceptada en parte**.

| Compensación | Qué hace |
|---|---|
| Se le abona | Una **rectificativa** por diferencias de su factura, que se ve antes de emitirla. Si el albarán aún no se ha facturado, un abono aparte en él, que saldrá en su factura |
| Se le vuelve a mandar | Un **albarán** nuevo sin precio, que no se factura. Mueve el almacén y sale en la traza |
| Lo devuelve | Abre una **devolución** con lo que falta ya escrito. Si el motivo es que **no les llegó**, no entra nada en el almacén: solo se le quita de lo que paga |
| Nada | Solo se le contesta |

- La mercancía se repone o se devuelve; un porte o un servicio solo se abona.
- No se abona más de lo que valía la línea: una indemnización no rebaja la base del IVA (LIVA, art. 78.Tres.1.º) y no va en una factura.
- Si la línea está en varias facturas, se corrige primero la última.
- La causa de la rectificativa es «Cambio de precio», y se puede poner otra.
- Compensar se puede hacer por partes. Una reposición o un abono en el albarán se deshacen anulando el albarán o quitando el abono: la reclamación vuelve a estar por compensar. Una rectificativa no se anula.
- Un albarán ya cerrado, anulado o facturado en parte no admite el abono aparte: lo dice, y se elige otra compensación.

## Seguimiento, fotos y papel

- **Seguimiento**: cada paso queda apuntado con su fecha y quién lo hizo, y se pueden añadir apuntes.
- **Fotos y documentos**: hasta 20 por reclamación (JPG, PNG, WEBP o PDF de hasta 5 MB). Las fotos de más de 1 MB se reducen antes de subirlas.
- **Impreso** en el idioma del cliente: mientras no se ha contestado es un **acuse de recibo**; después, la **respuesta**, con lo que se le reconoce y cómo se le compensa. Lleva las fotos. La **hoja interna** añade el
  seguimiento y las notas, y no se manda.
- **Enviar** lo manda al correo escrito en «Quién reclama» o, si no hay, al general del cliente, y queda apuntado.
- **Lista** en PDF o en hoja de cálculo, con los filtros de la pantalla.

## Resumen

**Ventas › Resumen de reclamaciones** (`/resumen-reclamaciones`): cuántas hay, cuántas se aceptan, cuánto se reclama, cuánto se reconoce y cuántos días se tarda en contestar, por motivo, cliente, artículo, persona que la
lleva o mes. Se imprime y se pasa a una hoja de cálculo. Los importes van en euros.

## Los motivos

Son los mismos de las devoluciones, en **Ventas › Motivos de devolución y reclamación**. Los de reclamación dicen además cómo se **propone compensar** y si es **porque no les llegó**.

## API

| Método | Ruta | Qué hace |
|---|---|---|
| GET | `/reclamaciones-venta` | La lista: `desde`, `hasta`, `clienteId`, `estado`, `motivoId`, `responsableId`, `albaranId`, `facturaId`, `pendientes`, `vencidas`, `texto` |
| GET | `/reclamaciones-venta/lista.pdf`, `/lista.csv` | La misma, para imprimir o para una hoja de cálculo |
| GET | `/reclamaciones-venta/resumen?por=` (y `.pdf`, `.csv`) | `Motivo`, `Cliente`, `Articulo`, `Responsable` o `Mes`, con `desde` y `hasta` |
| GET | `/reclamaciones-venta/reclamable?clienteId=` (o `albaranId=`, `facturaId=`) | Lo que se ha llevado |
| GET | `/reclamaciones-venta/opciones` | Los días para contestar y quién la puede llevar |
| POST | `/reclamaciones-venta` | La apunta |
| GET, PUT | `/reclamaciones-venta/{id}` | La lee; cambia sus datos y, si no se ha contestado, lo que reclama |
| POST | `/reclamaciones-venta/{id}/estudiar`, `/resolver`, `/cerrar`, `/reabrir`, `/anular`, `/apuntes` | Sus pasos |
| POST | `/reclamaciones-venta/{id}/abonar` (y `/prever`), `/reponer` | La compensan |
| GET, POST, DELETE | `/reclamaciones-venta/{id}/adjuntos` | Las fotos y los documentos |
| GET, POST | `/reclamaciones-venta/{id}/pdf`, `/destinatarios`, `/enviar` | El impreso y su correo |

Leer pide `factura.leer`; lo demás, `factura.emitir`; la hoja de cálculo, `datos.exportar`. La devolución que compensa se hace en `/devoluciones-venta` con `reclamacionId`.

## Persistencia y pruebas

- Migración `ReclamacionesDeVenta`: `reclamacion_venta`, con sus líneas, compensaciones, apuntes y adjuntos, y en `motivo_incidencia` cómo se compensa y si es porque no llegó.
- Las series tienen su tipo, `ReclamacionVenta`. Por defecto, `RC`. El cierre de periodo no las afecta: no son un documento fiscal ni mueven mercancía.
- Quien compensa reserva antes sus facturas, sus albaranes y la reclamación, siempre en el mismo orden: dos a la vez no abonan dos veces lo mismo.
- `ReclamacionVentaTests` (reglas), `ReclamacionesVentaEndpointsTests` (de principio a fin, varias facturas, albarán sin facturar, reposición, devolución, fotos, plazos, permisos y aislamiento) y React
  `reclamaciones-venta.test.tsx`.
