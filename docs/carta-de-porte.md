# Carta de porte

La **carta de porte** es el **documento de control** del transporte de mercancías por carretera
(Orden FOM/2861/2012, art. 6). Identifica a quien contrata el transporte (cargador), al destinatario y al
transportista efectivo. Indica de dónde a dónde va la mercancía, qué es y cuánto pesa, y en qué vehículo
viaja. Se emiten dos ejemplares, uno para el cargador y otro para el transportista, y se guardan un año.

Aquí es un documento por empresa con su PDF. El transportista, el vehículo, el semirremolque y el conductor
se eligen de la ficha del transportista (T7c2a) y la carta guarda una copia de sus datos.

La carta puede salir de un **albarán** (A7c3b): trae el cliente, el destino, los portes, el transportista con su
vehículo y su conductor, las fechas y la mercancía con sus lotes, y calcula de las fichas de los artículos los
bultos, el peso, el volumen y lo que pide el ADR. Con mercancías peligrosas, la carta es también el documento
de transporte del ADR (5.4.1).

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
| Mercancías | Hasta 200 líneas en su orden: artículo y cantidad (o solo texto), descripción, **lote** (trazabilidad hasta el cliente), embalaje, bultos, peso (kg, con gramos) y volumen (m³, con litros); totales |
| Mercancía peligrosa | Por línea: su descripción del ADR (número ONU, nombre, etiquetas, grupo de embalaje y túnel), categoría de transporte, litros o kilos y cómo va (`Completo`, `CantidadLimitada`, `Exento`) |
| Albarán | El albarán del que sale, con su número copiado |
| Observaciones | Texto libre que se imprime (hasta 1.000 caracteres) |

### Datos pendientes del documento de control

La carta calcula `DatosPendientes`, la lista de lo que le falta para circular:

- NIF o domicilio del cargador;
- transportista o su NIF;
- origen o destino;
- peso (y el de cada línea que no lo tenga, cuando otras sí);
- matrícula del vehículo;
- matrícula del semirremolque, cuando el vehículo es una cabeza tractora.

Es un **aviso, no un bloqueo**: la carta se emite igual y el aviso sale en la ficha, en la lista y en el
PDF. No aplica a una carta anulada ni con medios propios. Con una agencia no se pide matrícula, porque el
vehículo lo pone la agencia.

## Desde un albarán

`GET /cartas-porte/propuesta?albaranId=` devuelve la carta sin guardar, para revisarla. `POST /cartas-porte` con
`albaranId` y sin líneas hace lo mismo y la guarda. Lo que ya se haya indicado no se toca.

- **Destinatario**: el cliente del albarán. El destino es su dirección de envío; a otro destinatario no le vale.
- **Fechas**: la carga es la fecha de salida o la del albarán, nunca anterior a hoy; la entrega, la de llegada si no
  es anterior a la carga.
- **Transportista**: el del albarán con su matrícula y su conductor. Si está de baja, la carta queda sin
  transportista.
- **Mercancía**: las líneas del mismo artículo se juntan, porque van en los mismos bultos. Los servicios no salen. Las
  líneas sin artículo salen con su texto, para completarlas.
- **Lotes**: los que salieron de existencias con ese albarán. Con varios, cada uno con su cantidad: `L-1 (10), L-2 (4)`.
- Un albarán con solo servicios → `cartaporte.albaran_sin_mercancia`. Uno que no existe → `cartaporte.albaran_no_existe`.
- Un albarán puede tener más de una carta (dos camiones): la pantalla avisa de las que ya tiene.

## Bultos, peso y volumen

`POST /cartas-porte/calcular` con `{ lineas: [{ productoId, cantidad, aGranel }] }` da una línea de carta por artículo:

- **Bultos**: la cantidad en la unidad de transporte del artículo, redondeada hacia arriba (9 garrafas en cajas de 4
  son 3 cajas).
- **Peso bruto**: el de las unidades más la tara de los bultos.
- **Volumen**: el de los bultos por fuera; si no está medido, el de lo que llevan.
- Un artículo que se cuenta en kilos o en litros no tiene bultos: o va a **granel** o hay que decir en qué va.
- La unidad se lee como corresponde a su cantidad: «1 garrafa», «48 garrafas», «2 ud».

## Mercancías peligrosas (ADR)

- La descripción sale de la entrada del ADR del artículo con su nombre técnico: `UN 3082 SUSTANCIA LÍQUIDA PELIGROSA
  PARA EL MEDIO AMBIENTE, N.E.P. (oxicloruro de cobre), 9, III, (-)`. A granel lleva delante el número de peligro.
- La cantidad es la de la carta en litros o en kilos, según la entrada.
- **Exención por cantidad (1.1.3.6)**: se suman los litros y los kilos por categoría de transporte y se multiplican:
  - categoría 0: nunca exenta;
  - categoría 1: por 50 (por 20 en UN 0081, 0082, 0084, 0241, 0331, 0332, 0482, 1005 y 1017);
  - categoría 2: por 3;
  - categoría 3: por 1;
  - categoría 4: no suma.
- Hasta 1.000 no hacen falta el certificado ADR del conductor ni los paneles naranja. Si pasa, la ficha avisa de que falta el
  conductor, de que su certificado no está o caduca antes de la carga y de que el vehículo no tiene marcado el
  equipo ADR.
- Las **cantidades limitadas** no suman: se dice su peso bruto (3.4.12). Lo exento (disposición especial 375) tampoco.
- El certificado del conductor (`adrHasta`) y el equipo del vehículo (`equipoAdr`) están en la ficha del transportista. La
  carta guarda copia de la fecha del certificado.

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
| `GET` | `/cartas-porte/albaranes?desde=` (albaranes con los que aún no se ha hecho ninguna carta) | `factura.leer` |
| `GET` | `/cartas-porte/propuesta?albaranId=` (la carta sin guardar y las que ya tiene el albarán) | `factura.leer` |
| `POST` | `/cartas-porte/calcular` | `factura.leer` |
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
  `bultos`, `pesoKg`, `productoId`, `cantidad`, `unidad`, `volumenM3` y `adr` (`texto`, `numeroOnu`, `categoria`,
  `cantidad`, `medida`, `regimen`).

## PDF

Documento de control en una página A4:

- **Cabecera**: «CARTA DE PORTE · Documento de control del transporte (Orden FOM/2861/2012)», número y
  expedición.
- **Cajas**: cargador contractual, destinatario y transportista efectivo (NIF, domicilio, autorización y
  modalidad); vehículo, semirremolque y conductor; origen, destino y fechas y condiciones.
- **Mercancías**: tabla con lote, embalaje, bultos, peso y, si se sabe, volumen, y su total (pesos a la española:
  `20.600,5`). Las peligrosas llevan debajo su descripción del ADR y su cantidad.
- **Mercancías peligrosas (ADR)**: lo que va de cada categoría de transporte, el valor calculado y si supera los límites de
  exención de 1.1.3.6; aparte, los kilos en cantidades limitadas.
- **Pie**: observaciones, firmas del cargador, del transportista y del destinatario, y el pie con los dos
  ejemplares y el año de conservación.
- **Avisos**: una caja naranja con los datos pendientes, o roja si la carta está anulada.

## Pantalla (React)

- **Lista** a página completa (`/cartas-porte`):
  - filtro por estado: Todas / Con datos pendientes / Anuladas;
  - búsqueda por número, destinatario, destino, transportista, matrícula o conductor;
  - columnas: número (con marcas *Anulada* y *ADR*), fecha, albarán, destinatario, destino, transportista con sus
    matrículas (tractora / remolque), bultos y peso con su suma, y documento de control (*Completo* /
    *Faltan N*). El fichero exportado lleva además la fecha de carga y la matrícula en su columna;
  - botón PDF en cada fila;
  - **Desde un albarán**: los albaranes sin carta desde una fecha (el último mes), con búsqueda.
- **Ficha** (`/cartas-porte/{id}`, `/cartas-porte/nuevo`) con pestañas:
  - **Datos**: fechas, destinatario (cliente o escrito), portes, ruta y cargador. Al elegir el cliente se
    ponen su domicilio, su dirección de envío como destino, sus portes y, en una carta nueva, su
    transportista habitual.
  - **Transporte**: transportista del maestro (sus datos de solo lectura) o escrito. El vehículo, el
    semirremolque y el conductor se eligen de su flota (los que están en uso y el que ya lleva la carta),
    o «Otro» para escribirlos. Si solo hay uno en uso, se pone solo. Muestra la descripción de los
    vehículos y avisa si una cabeza tractora va sin semirremolque. También lleva la temperatura.
  - **Mercancías (n)**: tabla editable y totales. «Añadir artículo» trae de su ficha bultos, peso, volumen y ADR, y se
    vuelven a calcular al cambiar la cantidad; «Escribir otra mercancía» es una línea libre. Debajo, el cuadro de
    mercancías peligrosas con sus puntos y sus avisos, y otro aviso si el peso pasa de la carga útil del vehículo.
  - **Notas**: observaciones y registro.
- Acciones: **Imprimir** (PDF con la sesión) y **Anular** (con motivo). Una carta anulada se abre de solo
  lectura.
- Los errores llevan a la pestaña del campo.

En la pantalla de **pedidos de venta**, cada albarán tiene su botón **Carta de porte**, que abre la carta ya rellena.

Pendiente para el módulo de Ventas: una sola carta para **varios albaranes** del mismo viaje, y la carta desde una
factura sin albarán.

## Tests

- **Unitarios**: `CartaPorteTests` (33) cubren:
  - totales y orden, serie y matrícula normalizada;
  - datos pendientes por modalidad;
  - rechazos de destinatario, mercancías, pesos, matrículas, remolque y conductor (DNI/NIE válidos y
    pasaporte);
  - fechas, redondeo a gramos, corrección, ejercicio del número y anulación;
  - domicilio y modalidad.
- `CartaPorteAdrTests`: puntos por categoría y sus excepciones, cantidades limitadas y exentas, límite de 1.000 y peso por
  línea. `TransporteArticuloTests` y `UnidadesMedidaTests`: bultos, peso, volumen y unidad en plural.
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
- `CartaPorteAlbaranTests` (5): la carta que sale de un albarán con sus lotes, bultos y ADR; lo que ya se había indicado;
  albaranes sin carta; cálculo a granel; y rechazos.
- **React**: `cartas-porte.test.tsx` cubre:
  - cuerpo, validaciones, números a la española, domicilios y pestañas de error;
  - lista y filtros;
  - carta nueva con cliente, habitual y flota;
  - sin mercancías;
  - cambio de conductor;
  - error del servidor;
  - imprimir y anular;
  - la carta desde un albarán, el cálculo al cambiar la cantidad y los puntos del ADR.
