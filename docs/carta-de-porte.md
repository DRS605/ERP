# Carta de porte

La **carta de porte** es el **documento de control** del transporte de mercancías por carretera
(Orden FOM/2861/2012, art. 6). Identifica a quien contrata el transporte (cargador), al destinatario y al
transportista efectivo. Indica de dónde a dónde va la mercancía, qué es y cuánto pesa, y en qué vehículo
viaja. Se emiten dos ejemplares, uno para el cargador y otro para el transportista, y se guardan un año.

Aquí es un documento por empresa con su PDF. El transportista, el vehículo, el semirremolque y el conductor
se eligen de la ficha del transportista (T7c2a) y la carta guarda una copia de sus datos.

## Qué lleva

| Bloque | Datos |
|---|---|
| Cabecera | Número correlativo por empresa, serie y ejercicio (`SERIE·AÑO/00001`), fecha de expedición, estado (`Emitida` / `Anulada`) con motivo y fecha de anulación |
| Cargador contractual | Razón social, NIF y domicilio de la empresa emisora (copiados al emitir; una carta antigua sin NIF o domicilio los completa al corregirla) |
| Destinatario | Cliente del maestro (nombre, NIF y domicilio fiscal copiados) o datos escritos a mano |
| Ruta | Lugar de origen (por defecto, el domicilio de la empresa) y de destino (por defecto, la **dirección de envío** predeterminada del cliente; si no tiene, su domicilio) |
| Transportista efectivo | Del maestro: nombre, NIF, domicilio, autorización de transporte y **modalidad** según su clase (carretera, agencia, medios propios; con medios propios, NIF y domicilio de la empresa). También puede escribirse a mano |
| Vehículo | Matrícula (normalizada: `4521 kbd` → `4521KBD`) y descripción de la flota («Cabeza tractora · Volvo FH 500»); si es cabeza tractora, la carta pide el semirremolque |
| Semirremolque o remolque | Matrícula y descripción («Semirremolque · Schmitz SKO · frigorífico») |
| Conductor | Nombre y DNI/NIE (validado; un pasaporte u otro documento se admite sin validar) |
| Fechas y condiciones | Fecha de carga, fecha de entrega (no anterior a la carga), portes (`Pagados` / `Debidos`; por defecto los del cliente) y temperatura de transporte |
| Mercancías | Hasta 200 líneas en su orden: descripción, **lote** (trazabilidad hasta el cliente), embalaje, bultos y peso (kg, con gramos); totales |
| Observaciones | Texto libre que se imprime (hasta 1.000 caracteres) |

### Datos pendientes del documento de control

La carta calcula `DatosPendientes`, la lista de lo que le falta para circular:

- NIF o domicilio del cargador;
- transportista o su NIF;
- origen o destino;
- peso;
- matrícula del vehículo;
- matrícula del semirremolque, cuando el vehículo es una cabeza tractora.

Es un **aviso, no un bloqueo**: la carta se emite igual y el aviso sale en la ficha, en la lista y en el
PDF. No aplica a una carta anulada ni con medios propios. Con una agencia no se pide matrícula, porque el
vehículo lo pone la agencia.

## Reglas al elegir de la ficha del transportista

- **Transportista**:
  - si no existe → `cartaporte.transportista_no_existe`;
  - si está de baja → `cartaporte.transportista_de_baja`, solo en una carta nueva o al cambiarlo;
  - una carta que ya lo llevaba conserva su copia y se puede seguir corrigiendo.
- **Transportista habitual**: en una carta nueva para un cliente sin transportista indicado, se propone el
  habitual del cliente (o el de su ruta de reparto), si está de alta.
- **Vehículo** elegido por id:
  - ha de ser de ese transportista → `vehiculo_ajeno`, o `vehiculo_sin_transportista` sin transportista del
    maestro;
  - no puede ser un remolque → `vehiculo_es_remolque`;
  - ha de estar en uso → `vehiculo_fuera_de_uso`, solo si la matrícula cambia.
- **Remolque** elegido por id: las mismas reglas → `remolque_ajeno`, `remolque_no_es_remolque`,
  `remolque_fuera_de_uso`; no puede repetir la matrícula del vehículo → `remolque_igual`.
- **Matrícula escrita a mano**: si coincide con un vehículo de la flota, la carta toma su descripción y sabe
  si es tractora.
- **Conductor**: ha de ser del transportista (`conductor_ajeno`) y estar en activo (`conductor_inactivo`, si
  cambia).
- **Corrección parcial**: si el cliente o el transportista no cambian, se conservan sus copias aunque el
  cuerpo traiga sus textos vacíos. Así la ficha puede enviar la carta entera sin borrar nada.

## Corregir y anular

- `PUT /cartas-porte/{id}` corrige por partes (lo que no llega se conserva). Las mercancías se sustituyen
  enteras y se renumeran en su orden. Errores:
  - fecha de expedición de otro ejercicio que el de su número → `cartaporte.ejercicio`;
  - carta anulada → `cartaporte.anulada`.
- `POST /cartas-porte/{id}/anular` con `{ motivo }` (obligatorio, hasta 300 caracteres). La carta conserva
  su número y sus datos, pero ya no se puede tocar (`cartaporte.ya_anulada` si se repite). Su PDF sale
  marcado **ANULADA** con el motivo.
- Un transportista con cartas de porte **no se puede eliminar** (409 con «cartas de porte»): se da de baja.

## API

| Método | Ruta | Permiso |
|---|---|---|
| `GET` | `/cartas-porte` (resumen: estado, transportista, matrículas, totales y nº de datos pendientes) | `factura.leer` |
| `GET` | `/cartas-porte/{id}` | `factura.leer` |
| `GET` | `/cartas-porte/{id}/pdf` | `factura.leer` |
| `POST` | `/cartas-porte` | `factura.crear` |
| `PUT` | `/cartas-porte/{id}` | `factura.crear` |
| `POST` | `/cartas-porte/{id}/anular` | `factura.crear` |

Cuerpo de alta o corrección (`CrearCartaPorteComando`):

- **Destinatario y ruta**: `destinatarioClienteId` o `destinatarioNombre` / `Nif` / `Domicilio`;
  `lugarOrigen`, `lugarDestino`.
- **Fechas y condiciones**: `fechaExpedicion`, `fechaCarga`, `fechaEntrega`, `portes`, `temperatura`.
- **Transportista**: `modalidad`, y `transportistaId` o `transportistaNombre` / `Nif` / `Domicilio` /
  `Autorizacion`.
- **Vehículo, remolque y conductor**: `vehiculoId` o `matricula`; `remolqueId` o `matriculaRemolque`;
  `conductorId` o `conductorNombre` / `conductorDocumento`.
- **Resto**: `observaciones`, `serie`, `albaranId`, y `lineas[]` con `descripcion`, `lote`, `embalaje`,
  `bultos` y `pesoKg`.

## PDF

Documento de control en una página A4:

- **Cabecera**: «CARTA DE PORTE · Documento de control del transporte (Orden FOM/2861/2012)», número y
  expedición.
- **Cajas**: cargador contractual, destinatario y transportista efectivo (NIF, domicilio, autorización y
  modalidad); vehículo, semirremolque y conductor; origen, destino y fechas y condiciones.
- **Mercancías**: tabla con lote, embalaje, bultos y peso, y su total (pesos a la española: `20.600,5`).
- **Pie**: observaciones, firmas del cargador, del transportista y del destinatario, y el pie con los dos
  ejemplares y el año de conservación.
- **Avisos**: una caja naranja con los datos pendientes, o roja si la carta está anulada.

## Pantalla (React)

- **Lista** a página completa (`/cartas-porte`):
  - filtro por estado: Todas / Con datos pendientes / Anuladas;
  - búsqueda por número, destinatario, destino, transportista, matrícula o conductor;
  - columnas: número (con marca *Anulada*), expedición, carga, destinatario, destino, transportista,
    matrículas (tractora / remolque), bultos y peso con su suma, y documento de control (*Completo* /
    *Faltan N*);
  - botón PDF en cada fila.
- **Ficha** (`/cartas-porte/{id}`, `/cartas-porte/nuevo`) con pestañas:
  - **Datos**: fechas, destinatario (cliente o escrito), portes, ruta y cargador. Al elegir el cliente se
    ponen su domicilio, su dirección de envío como destino, sus portes y, en una carta nueva, su
    transportista habitual.
  - **Transporte**: transportista del maestro (sus datos de solo lectura) o escrito. El vehículo, el
    semirremolque y el conductor se eligen de su flota (los que están en uso y el que ya lleva la carta),
    o «Otro» para escribirlos. Si solo hay uno en uso, se pone solo. Muestra la descripción de los
    vehículos y avisa si una cabeza tractora va sin semirremolque. También lleva la temperatura.
  - **Mercancías (n)**: tabla editable y totales.
  - **Notas**: observaciones y registro.
- Acciones: **Imprimir** (PDF con la sesión) y **Anular** (con motivo). Una carta anulada se abre de solo
  lectura.
- Los errores llevan a la pestaña del campo.

Pendiente para el módulo de Ventas: **rellenar la carta desde un albarán**, con sus líneas, lotes y
transportista. El campo `albaranId` ya existe y se valida.

## Tests

- **Unitarios**: `CartaPorteTests` (33) cubren:
  - totales y orden, serie y matrícula normalizada;
  - datos pendientes por modalidad;
  - rechazos de destinatario, mercancías, pesos, matrículas, remolque y conductor (DNI/NIE válidos y
    pasaporte);
  - fechas, redondeo a gramos, corrección, ejercicio del número y anulación;
  - domicilio y modalidad.
- `TransportistaTests` (+1): descripción del vehículo con «frigorífico» una sola vez.
- **Integración**: `CartaPorteEndpointsTests` (16) cubre:
  - lote y embalaje;
  - totales, numeración y datos pendientes con PDF;
  - flota del transportista con el habitual propuesto, destino de envío, portes del cliente y PDF del
    documento de control, más un guardado con la forma de la ficha que conserva lo tomado de los maestros;
  - 8 errores de flota y conductor;
  - matrícula escrita de la flota;
  - corrección parcial, ejercicio del número, anulación y PDF anulado;
  - transportista de baja y no eliminable con cartas.
- **React**: `cartas-porte.test.tsx` (9) cubre:
  - cuerpo, validaciones, números a la española, domicilios y pestañas de error;
  - lista y filtros;
  - carta nueva con cliente, habitual y flota;
  - sin mercancías;
  - cambio de conductor;
  - error del servidor;
  - imprimir y anular.
