# Módulo Aprobaciones (control de firmas y segregación de funciones)

Añade **control interno** al ERP: exigir la aprobación de una **segunda persona** antes de dar por
buena una operación relevante (una factura, un pago, un gasto…) y garantizar la **segregación de
funciones (SoD, *segregation of duties*)** — quien **solicita** una operación **no puede aprobarla**
él mismo. Es un requisito habitual en empresas medianas y grandes para prevenir fraude y errores.

El módulo es **transversal y ligero**: no obliga a ningún otro módulo a integrarse con él. Otros
módulos pueden consultarlo mediante el puerto `IFlujoAprobaciones` (en el núcleo) para preguntar si
una operación requiere aprobación y abrir la solicitud correspondiente, sin acoplarse a la
persistencia de Aprobaciones.

## Reglas por umbral

`ReglaAprobacion` { TipoDocumento (Factura, Gasto, Pago…), **UmbralImporte**, Activa } por empresa
(RLS). La regla `Requiere(importe)` devuelve verdadero cuando está **activa** y el importe es **mayor
o igual** al umbral. Configurar el mismo tipo de documento **actualiza** la regla (no duplica; hay
índice único `empresa+tipo_documento`). El tipo de documento se **normaliza** (recorta espacios) y no
puede quedar vacío; el umbral no puede ser negativo. El del pedido de compra es `Pedido`; `PedidoCompra`, como lo llamaba la pantalla de
reglas, vale por él: hasta C1 una regla guardada así no se aplicaba (la migración `ReglaDePedidoDeCompra` las corrige).

- `GET /aprobaciones/reglas` — lista las reglas de la empresa.
- `PUT /aprobaciones/reglas` — crea o actualiza la regla de un tipo (permiso `aprobacion.configurar`).
- `GET /aprobaciones/requiere?tipoDocumento=&importe=` — indica si esa operación exige aprobación.

## Solicitudes y segregación de funciones

`SolicitudAprobacion` { TipoDocumento, DocumentoId, Referencia, Importe, **SolicitanteUsuarioId**,
Estado, AprobadorUsuarioId?, Motivo?, CreadoEn, ResueltaEn? } por empresa (RLS). El estado sigue la
máquina `Pendiente → Aprobada | Rechazada | Anulada`; una vez resuelta **no** vuelve a cambiar. Queda **anulada** cuando
su documento cambia o se cancela antes de resolverla (`IFlujoAprobaciones.AnularSolicitudAsync`); si el cambio también la necesita, se abre otra.

El **solicitante** es siempre el **usuario actual** (se toma del token, no del cuerpo de la petición).
Al **aprobar** o **rechazar** se valida en el **dominio**:

- La solicitud debe estar **pendiente** (no se resuelve dos veces).
- El aprobador debe estar identificado.
- **SoD**: `aprobadorUsuarioId != solicitanteUsuarioId`. Si coinciden, la operación falla con
  `Error.Conflicto("aprobacion.segregacion")` → **HTTP 409**. El solicitante no puede aprobar **ni
  rechazar** su propia solicitud.

Al resolverse, el agregado registra el evento de dominio `SolicitudResuelta` (aprobada o rechazada),
que la infraestructura publica tras el `SaveChanges` (queda en la auditoría como el resto de eventos).

- `GET /aprobaciones/solicitudes[?estado=Pendiente|Aprobada|Rechazada|Anulada]` — lista, opcionalmente por estado.
- `POST /aprobaciones/solicitudes` — abre una solicitud (el solicitante es el usuario actual).
- `POST /aprobaciones/solicitudes/{id}/aprobar` — aprueba (permiso `aprobacion.aprobar`; SoD aplicada).
- `POST /aprobaciones/solicitudes/{id}/rechazar` — rechaza con motivo (permiso `aprobacion.aprobar`).

## Permisos

Dos permisos nuevos en el núcleo, incluidos en `Permisos.Todos` (el rol **Propietario** los recibe
automáticamente):

- `aprobacion.configurar` — definir las reglas por umbral.
- `aprobacion.aprobar` — resolver (aprobar/rechazar) solicitudes.

Consultar reglas, la comprobación de si una operación requiere aprobación, listar y **abrir**
solicitudes solo exige estar autenticado (cualquier usuario de la empresa puede pedir una aprobación;
únicamente **resolverla** requiere el permiso).

## Interfaz de usuario

Pantalla **Aprobaciones** en el menú lateral: gestión de las **reglas por umbral** (alta/edición con
activación) y bandeja de **solicitudes** con su estado. En una solicitud propia la UI muestra
«Requiere otra firma» en vez de los botones de aprobar/rechazar, reflejando la SoD antes incluso de
llamar al servidor.

## Persistencia

Esquema **`aprobaciones`** con dos tablas (RLS por empresa):

- `regla_aprobacion` — índice único `empresa+tipo_documento`.
- `solicitud_aprobacion` — índice `empresa+estado+creado_en`; `estado` persistido como texto.

## Enforcement en el origen: gastos por umbral

El motor ya **retiene documentos** en su origen. Primer consumidor: **Gastos**.

- Al **registrar un gasto** iniciado por un usuario, el caso de uso `RegistrarGasto` consulta
  `IFlujoAprobaciones.RequiereAprobacionAsync(empresa, "Gasto", total)`. Si supera el umbral, el gasto
  queda en estado **`PendienteAprobacion`**, **no se contabiliza ni se paga**, y se abre
  automáticamente la solicitud (`AbrirSolicitudAsync`). El solicitante es el usuario que lo registra,
  por lo que **no podrá aprobarlo él mismo** (SoD).
- Mientras está pendiente se **retira el evento de alta** del gasto: no genera asiento ni webhooks
  hasta que se apruebe.
- Al **aprobar**, el gasto pasa a **registrado** y entonces **sí** se contabiliza. Al **rechazar**,
  queda **anulado** y nunca llega a los libros.
- Los gastos generados por **otros flujos** (recepción de facturas, contabilización) no pasan por el
  control (no hay un usuario solicitante); se tratarán en una fase posterior.

La propagación de la decisión al documento se hace con un puerto transversal nuevo,
`IAplicadorResolucionAprobacion` (núcleo): cada módulo dueño de un tipo de documento lo implementa
(Gastos lo hace para «Gasto») y el módulo de Aprobaciones invoca a **todos** los aplicadores
registrados al aprobar o rechazar; cada uno actúa solo sobre su tipo. Así, extender el control a
**pedidos de compra** o **facturas** es añadir su aplicador, sin tocar el módulo de Aprobaciones.

## Enforcement en el origen: pedidos de compra por umbral

Segundo consumidor: **Compras** (tipo de documento **«Pedido»**). Aquí el punto de control es la
**confirmación** del pedido, que es el compromiso real con el proveedor (crear el borrador no tiene
efecto).

- Al **confirmar** un pedido en borrador iniciado por un usuario, `DecidirPedido.ConfirmarAsync`
  consulta `IFlujoAprobaciones.RequiereAprobacionAsync(empresa, "Pedido", total)`. Si supera el umbral,
  el pedido queda en **`PendienteAprobacion`** (no se confirma, por lo que **no puede recibirse ni
  facturarse**) y se abre la solicitud. El solicitante no podrá aprobarlo él mismo (SoD).
- Al **aprobar**, el pedido pasa a **Confirmado** y sigue su curso normal (recibir → facturar). Al
  **rechazar**, queda **Cancelado**.
- Los pedidos confirmados por **flujos internos** (p. ej. aprovisionamiento automático) usan la
  sobrecarga sin solicitante y no pasan por el control.

El aplicador es `AplicadorResolucionPedidos` (Compras); el estado es columna de texto (sin migración).

## Enforcement en el origen: facturas de venta por umbral

Tercer consumidor: **Facturación** (tipo de documento **«Factura»**). Una factura es **inmutable** al
emitirse (lleva número correlativo y sello VeriFactu), así que no se puede crear en borrador y numerar
después: el control gatea **antes** de emitir.

- Al **emitir** una factura iniciada por un usuario, `EmitirFactura` proyecta el total con una factura
  provisional (número 0) y consulta `IFlujoAprobaciones.RequiereAprobacionAsync(empresa, "Factura",
  total)`. Si supera el umbral, **no se emite**: se guarda el comando de emisión completo en una
  `SolicitudFacturaPendiente` (tabla nueva) y se abre la solicitud. El solicitante no puede aprobarla
  (SoD).
- Al **aprobar**, el aplicador `AplicadorResolucionFacturas` deserializa el comando y **emite la
  factura de verdad** (número + huella VeriFactu + contabilización + cartera + stock), marcando la
  solicitud como emitida. Al **rechazar**, la solicitud se descarta y no se emite nada.
- Los flujos internos (ciclo de venta, facturación recurrente, facturar proyecto) pasan `Guid.Empty` y
  no pasan por el control.

Requiere **migración** (tabla `solicitud_factura_pendiente`), a diferencia de gastos y pedidos.

## Enforcement en el origen: recepción de facturas de proveedor

Los gastos que entran por **recepción** (buzón de facturas de proveedor) también pasan por el control:
al **contabilizar** una factura recibida, el usuario que la contabiliza es el solicitante, así que si
el gasto supera el umbral (tipo «Gasto») queda **`PendienteAprobacion`** igual que un gasto manual. El
puerto `IContabilizador` lleva ahora el `solicitanteUsuarioId`; los flujos sin usuario (facturar un
pedido de compra) pasan `Guid.Empty` y no se gatean.

## Siguiente paso

El motor por umbral cubre ya **gastos** (manuales y por recepción), **pedidos de compra** y **facturas
de venta**. Extensiones futuras: reglas por tipo de tercero o centro, varios niveles de firma.

## Tests

- **Unitarios** (dominio): la regla activa exige a partir del umbral y la inactiva nunca; rechazo de
  tipo vacío y umbral negativo; un aprobador **distinto** puede aprobar (con evento
  `SolicitudResuelta`); la **SoD** impide que el solicitante apruebe **y** rechace; no se resuelve dos
  veces; el motivo se guarda al rechazar; referencia y solicitante vacíos rechazados.
- **Integración**: configurar una regla y consultar `requiere` por debajo/encima del umbral (y que
  reconfigurar el mismo tipo no duplica); abrir una solicitud y listar las pendientes; la **SoD**
  extremo a extremo (el propietario, único usuario, crea la solicitud y al intentar aprobarla y
  rechazarla obtiene **409** y sigue pendiente); referencia vacía da **400**.
- **Enforcement en el origen** (integración extremo a extremo, con un segundo propietario invitado):
  - *Gastos*: bajo umbral → registrado; sobre umbral → `PendienteAprobacion` + solicitud; autoaprobar
    **409** (SoD); otro usuario aprueba → registrado; rechazar → anulado.
  - *Pedidos de compra*: confirmar bajo umbral → confirmado; confirmar sobre umbral →
    `PendienteAprobacion` + solicitud; autoaprobar **409** (SoD); otro usuario aprueba → confirmado;
    rechazar → cancelado. Más unitarios de dominio de las transiciones del pedido.
  - *Facturas de venta*: emitir bajo umbral → emitida con número; emitir sobre umbral → **no se emite**,
    queda `PendienteAprobacion` + solicitud (sin número); autoaprobar **409** (SoD); otro usuario
    aprueba → la factura se emite de verdad y aparece con número; rechazar → no se emite nada. Más
    unitarios de dominio de la `SolicitudFacturaPendiente`.
  - *Recepción*: contabilizar una factura recibida bajo umbral → gasto registrado; sobre umbral → el
    gasto generado queda `PendienteAprobacion` + solicitud.
