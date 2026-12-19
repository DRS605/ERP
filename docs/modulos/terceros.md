# Módulo Terceros

Gestiona **clientes y proveedores** de cada empresa (ambos multiempresa, con RLS).

Gestión de **clientes** de cada empresa. Es el primer módulo puramente multiempresa (todo su dato
lleva `empresa_id`, con filtro global y RLS).

## Modelo

`Cliente` { Nombre (obligatorio), NifFiscal (opcional, texto — admite clientes extranjeros), Email,
Direccion, PorcentajeIrpfDefecto (0–60 %, se prerrellena al facturar), **RecargoEquivalencia**
(minorista: todas sus facturas, tickets y rectificativas llevan el recargo; ver `facturacion.md`), **Iban / MandatoReferencia /
MandatoFecha** (opcionales, para domiciliar sus recibos en una remesa SEPA), **Tipo** (categoría
opcional del cliente, usada por las reglas de contabilización), Activo }. El proveedor incorpora
igualmente un campo **Tipo** (categoría para elegir la cuenta de gasto).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/clientes` | JWT + empresa | Lista los clientes activos. |
| `GET` | `/clientes/buscar` | JWT + empresa | Búsqueda paginada de clientes: `texto` (nombre/NIF/email), `incluirInactivos`, `pagina`, `tamanoPagina`. |
| `GET` | `/proveedores/buscar` | JWT + empresa | Búsqueda paginada de proveedores (mismos parámetros). |
| `GET` | `/clientes/{id}` | JWT + empresa | Obtiene un cliente. |
| `POST` | `/clientes` | permiso `cliente.gestionar` | Crea un cliente. **201** |
| `PUT` | `/clientes/{id}` | permiso `cliente.gestionar` | Actualiza un cliente. |
| `POST` | `/clientes/importar` | permiso `cliente.gestionar` | Importa clientes desde CSV. |

## Importación CSV

`POST /clientes/importar` con `{ contenido, previsualizar }` da de alta clientes por lotes. El lector
(`AlxorCore.Api.Comun.LectorCsv`) detecta el separador (`;`, `,` o tabulador) y respeta los campos
entrecomillados; las columnas se reconocen por nombre (p. ej. *nombre/razón social*, *nif/cif/dni*,
*email*, *irpf*). En **previsualización** valida sin crear y devuelve las filas con error (número de
línea + motivo); al **confirmar** crea las válidas en una transacción. Productos usa el mismo patrón
en `/productos/importar` (columnas *nombre*, *código/ean*, *precio*, *iva*, *tipo*).

## Persistencia

- Esquema **`terceros`**, tabla `cliente` (con RLS por empresa).
- El repositorio implementa tanto la escritura (`IRepositorioClientes`) como las consultas de
  lectura (`IConsultaClientes`), que también consumirá **Facturación** para tomar los datos del
  cliente al emitir una factura.

## Tests

- **Unitarios**: validaciones de `Cliente` (nombre, IRPF), creación/actualización/desactivación.
- **Integración**: CRUD completo y **aislamiento por empresa** (una empresa no ve los clientes de
  otra).


## Proveedores

`Proveedor` { Nombre, NifFiscal opcional, Email, Direccion, PorcentajeIrpfDefecto, **ClaveRetencion**,
**FormaPago** (forma de pago habitual: transferencia, domiciliación, efectivo, tarjeta, pagaré,
confirming u otro), Activo }. CRUD en `/proveedores` (escritura con permiso `gasto.gestionar`). Los
usa el módulo Gastos para enlazar cada gasto a un proveedor y copiar su nombre y su NIF.

`ClaveRetencion` (opcional, columna `clave_retencion`) es la clave con la que se declara lo que se le
retiene: `G01`…`G03`, `H01`…`H04` (111 y 190) o `ARR` (alquiler, 115); vacía equivale a G01. Una
clave que no existe da 400 `retencion.clave_invalida`. Ver
[modelos de retenciones](modelos-retenciones-irpf.md).

## Sujetos (identidad fiscal raíz) y roles

Hasta ahora `Cliente` y `Proveedor` eran entidades planas e independientes: el mismo NIF que compra y
vende se daba de alta **dos veces**. El agregado **`Sujeto`** corrige esa raíz.

Un **`Sujeto`** es la persona física o jurídica a la que se refiere cualquier tercero. Guarda la
identidad fiscal **única por grupo**: { TipoSujeto (física/jurídica), TipoIdentificador (NIF, NIE,
pasaporte, NIF-IVA, otro), Identificador normalizado, Nombre/razón social, Apellidos (física),
PaisEmisor, Activo }. Cliente, Proveedor y (más adelante) Acreedor son **roles** que *cuelgan* de un
sujeto mediante `SujetoId`, sin duplicar identidad ni historial. Un mismo sujeto puede ser a la vez
cliente y proveedor.

- **Identificador normalizado**: al guardarlo se conservan solo letras y dígitos y se pasa a
  mayúsculas (`B-12.345.674` → `B12345674`), de modo que las variantes de un mismo NIF se reconocen
  como el mismo sujeto.
- **Unicidad**: índice único parcial `(grupo_id, identificador)` cuando hay identificador. El
  consumidor final sin NIF se admite (identificador nulo, sin tipo).
- **Dedupe**: `POST /sujetos/resolver` **resuelve o crea** un sujeto por su identificador: si ya
  existe uno con ese NIF lo reutiliza (devuelve `creado:false`); si no, lo da de alta. Es la pieza que
  evita identidades duplicadas al dar de alta terceros.

### API

- `GET /sujetos?texto=&incluirInactivos=` — búsqueda paginada por nombre o identificador; cada sujeto
  indica los **roles** que desempeña (`esCliente`, `esProveedor`).
- `GET /sujetos/{id}` · `POST /sujetos` · `PUT /sujetos/{id}` — alta/edición (permiso
  `cliente.gestionar`; lectura `cliente.leer`).
- `POST /sujetos/resolver` — resolver-o-crear por identificador (dedupe).
- `POST /clientes/{id}/sujeto` y `POST /proveedores/{id}/sujeto` — vinculan (o desvinculan, con
  `sujetoId` nulo) el rol a un sujeto.

### Persistencia y tests

- Esquema `terceros`, tabla `sujeto` (RLS por grupo); `cliente.sujeto_id` y `proveedor.sujeto_id`
  añadidos de forma **aditiva** (migración `SujetoRaizTerceros`), sin romper lo existente.
- **Unitarios**: validación y normalización de `Sujeto`, `NombreCompleto`, intracomunitario,
  vinculación de rol. **Integración**: alta, dedupe por identificador, conflicto 409, un mismo sujeto
  como cliente y proveedor, búsqueda y aislamiento por grupo.

## Condiciones por empresa (overlay de terceros)

El cliente/proveedor es un maestro del **grupo**, pero sus **condiciones comerciales y contables
pueden diferir en cada empresa** del grupo (modelo Hispatec `ClientesEmpresas`/`ProveedoresEmpresa`).
`CondicionesTerceroEmpresa` guarda esa capa por empresa para cada tercero:

- `FormaPagoId` — forma de **cobro** (cliente) o de **pago** (proveedor) por defecto en esta empresa.
- `DiasVencimiento` (0 = usar los de la forma) y `DiaVencimientoFijo` (día del mes, habitual en
  domiciliaciones). Son los datos con los que la **cartera** (tesorería) calcula los vencimientos.
- `IbanDomiciliacion` — IBAN para domiciliar cobros (adeudos SEPA) o pagar por transferencia.
- `CuentaContable` — cuenta/subcuenta del tercero en esta empresa (null = la subcuenta automática que
  gestiona Contabilidad: 430/400 + correlativo).

### API

- `GET /clientes/{id}/condiciones` · `GET /proveedores/{id}/condiciones` — condiciones del tercero en
  la **empresa activa** (vacías si aún no tiene overlay).
- `PUT /clientes/{id}/condiciones` · `PUT /proveedores/{id}/condiciones` — fija (upsert) las
  condiciones (permisos `cliente.gestionar` / `gasto.gestionar`).

Persistencia: esquema `terceros`, tabla `condiciones_tercero_empresa` (RLS por empresa; único por
empresa+tipo+tercero), migración `CondicionesTerceroEmpresa`. **Tests**: unitarios de validación y
normalización; integración de upsert, relectura, independencia cliente/proveedor y validación de días.
UI: botón **«Condiciones»** en cada cliente y proveedor.

> Nota: el **plan contable, los asientos y la contabilización automática de facturas** (reglas de
> contabilización, subcuentas de tercero, pendientes, diario/mayor/balance, cuentas anuales, modelo
> 200, cierre) ya los proporciona el módulo **Contabilidad**; este overlay es la capa de terceros que
> lo complementa y que alimenta la cartera de tesorería.

## Bloqueo de tercero por proceso (Inc TER1)

Equivale al `AcreedorBloqueos` de Hispatec: permite **vetar operar con un tercero** en ventas, compras o
ambos, con **motivo obligatorio** y **vigencia** opcional. Es un control más fino que el límite de riesgo:
no mira importes, impide la operación. `BloqueoTercero` es **por empresa** y apunta al `SujetoId` (la
identidad fiscal compartida por los roles de cliente y proveedor), así que un bloqueo de «ventas» veta al
cliente y uno de «compras» veta al proveedor del mismo sujeto.

- `Proceso` — `Ventas`, `Compras` o `Todo`.
- `Motivo` — obligatorio; se muestra al intentar operar.
- `FechaInicio` / `FechaFin` — vigencia (ambas opcionales: sin fechas = indefinido).
- `Activo` — se **levanta** desactivándolo (no se borra, para conservar el histórico).

**Enforcement.** Al crear un **pedido de venta** se comprueba el bloqueo de `Ventas` del sujeto del cliente
(`cliente.bloqueado`, 409); al crear un **pedido de compra**, el de `Compras` del sujeto del proveedor
(`proveedor.bloqueado`, 409). El puerto de solo lectura `IBloqueosTercero.MotivoBloqueoActivoAsync` resuelve
el motivo del primer bloqueo vigente que aplique; la empresa activa la aplica el filtro multiempresa.

### API

- `GET /sujetos/{id}/bloqueos` — bloqueos del tercero en la empresa activa (`cliente.leer`).
- `POST /sujetos/{id}/bloqueos` — crea un bloqueo (proceso, motivo, vigencia) (`cliente.gestionar`).
- `DELETE /sujetos/bloqueos/{bid}` — levanta un bloqueo (`cliente.gestionar`).

Persistencia: esquema `terceros`, tabla `bloqueo_tercero` (empresa-scoped vía filtro multiempresa),
migración `BloqueoTercero`. **Tests**: unitarios de vigencia/proceso/levantar; integración del veto de
pedidos de venta y compra y de la independencia ventas↔compras del mismo sujeto.

## Direcciones, contactos y cuentas bancarias (1:N por sujeto)

El `Sujeto` deja de tener una única dirección embebida: ahora cuelgan de él tres colecciones **1:N**
(modelo Hispatec `Direcciones`/`PersonaContacto`/`CuentasBancariasSujeto`):

- **`DireccionSujeto`** — varias direcciones con su **uso** (fiscal, de envío/entrega, de facturación,
  otra), etiqueta, dirección postal y marca de predeterminada.
- **`ContactoSujeto`** — personas de contacto (nombre, cargo, teléfono, móvil, email, principal).
- **`CuentaBancariaSujeto`** — cuentas (IBAN normalizado, BIC, titular, predeterminada) para domiciliar
  cobros o pagar.

### API

- `GET/POST /sujetos/{id}/direcciones`, `PUT/DELETE /sujetos/direcciones/{did}`.
- `GET/POST /sujetos/{id}/contactos`, `PUT/DELETE /sujetos/contactos/{cid}`.
- `GET/POST /sujetos/{id}/cuentas-bancarias`, `PUT/DELETE /sujetos/cuentas-bancarias/{bid}`.

Persistencia: esquema `terceros`, tablas `direccion_sujeto`, `contacto_sujeto`,
`cuenta_bancaria_sujeto` (RLS por grupo; índice por sujeto), migración `ContactabilidadSujeto`.
**Tests**: unitarios de validación/normalización (IBAN, contacto) e integración del CRUD de las tres
colecciones. UI: botón **«Ficha»** en cada sujeto con las tres secciones.

## Código de cliente y proveedor

Cada cliente y proveedor tiene un **código** propio, único por grupo, que es la parte significativa de
su cuenta contable: con raíz `430` (clientes) / `400` (proveedores), el código `1` corresponde a la
cuenta `43000001`. Es lo que en Hispatec identifica al tercero en listados, búsquedas y documentos.

- **Autonumerado**: si no se indica, toma el siguiente libre del grupo (máximo numérico + 1). Es
  editable y se normaliza a su forma canónica (solo dígitos, sin ceros a la izquierda; `0001` = `1`).
- **Único por grupo**: índice único `(grupo_id, codigo)`; dos terceros no pueden compartir código.
- **Buscable**: el buscador de clientes/proveedores matchea por código además de nombre, NIF y email.
- **Cuenta derivada**: la ficha muestra la cuenta contable que resulta del código (`430`/`400` + código
  con ceros a la izquierda hasta la longitud de subcuenta). La asignación de la subcuenta de último
  nivel (modo Completo) sigue gestionándose en Contabilidad.

Migración `CodigoTercero` (columna `codigo` en `cliente` y `proveedor`).

> Pendiente (incremento de Contabilidad): el estilo de **auxiliares** (la `430` como cuenta de mayor y
> el código como auxiliar del apunte) frente al desglose en cuentas de último nivel.

## Maestro de tipos de cliente/proveedor

Los clientes y proveedores se clasifican por **tipo** elegido de un maestro propio (antes era texto
libre). Es la forma en que Hispatec agrupa terceros: el tipo aparece en la ficha y alimenta las reglas
de contabilización para elegir la cuenta.

- **Entidad `CategoriaTercero`** (por grupo): nombre, **ámbito** (`Cliente` / `Proveedor` / `Ambos`) y
  activo. El nombre es único por grupo (sin distinguir mayúsculas).
- **No rompe la contabilización**: la ficha sigue guardando el *nombre* del tipo en el tercero, que es
  con lo que casan las reglas de contabilización; el maestro solo aporta un vocabulario controlado.
- **Validación al guardar**: al crear o editar un cliente/proveedor, si se indica un tipo, el servidor
  comprueba que existe en el maestro y está **activo** para ese ámbito (los de `Ambos` valen para los
  dos); si no, responde **400** (`cliente.tipo_desconocido` / `proveedor.tipo_desconocido`). Un tipo
  vacío es válido (tercero sin clasificar).
- **Ficha**: el campo «Tipo» pasa a ser un desplegable alimentado por el maestro (filtrado por ámbito);
  si un tercero tenía un valor que ya no está en el maestro, se conserva marcado «(en desuso)» (al
  reeditar hay que elegir un tipo válido o dejarlo vacío para poder guardar).
- **Pantalla**: *Datos maestros → Tipos de cliente/proveedor* (crear, editar, activar/desactivar, borrar).

### API

- `GET /tipos-tercero?ambito=<Cliente|Proveedor|Ambos>&soloActivos=` — lista (el ámbito incluye los de
  `Ambos`).
- `POST /tipos-tercero`, `PUT /tipos-tercero/{id}`, `DELETE /tipos-tercero/{id}`.
- `GET /clientes/siguiente-codigo` y `GET /proveedores/siguiente-codigo` — siguiente código libre (para
  el botón «Siguiente» de la ficha).

Migración `CategoriaTercero` (tabla `categoria_tercero`).

## Acreedores frente a proveedores

Un proveedor puede marcarse como **acreedor** (campo `EsAcreedor`): un tercero que presta servicios
ajenos a la actividad principal (gestoría, suministros, servicios varios). La diferencia es la **cuenta
raíz**:

- **Proveedor** de la actividad → raíz **400**.
- **Acreedor** por prestaciones de servicios → raíz **410**.

El código del tercero funciona igual en ambos casos; lo que cambia es la raíz: el código `7` de un
proveedor es `40000007` y el de un acreedor `41000007`. El enum contable `TipoTerceroContable` gana el
valor `Acreedor` (raíz 410) y la ficha, el listado y la subcuenta usan 400 o 410 según la marca.

- **Ficha**: casilla «Es acreedor (cuenta 410…)»; la cuenta derivada y la subcuenta cambian en vivo.
- **Listado**: columna «Clase» (Proveedor / Acreedor).

Migración `ProveedorAcreedor` (columna `es_acreedor`).

## Comerciales / agentes

Maestro de **comerciales/agentes** del grupo. Se dan de alta una vez y se asignan a los clientes desde
su ficha para saber quién los atiende y con qué **comisión por defecto**, base para liquidar comisiones
de venta (Hispatec lo resuelve igual: agente en la ficha del cliente que arrastra el documento de venta).

- **Entidad `Comercial`** (por grupo): nombre, email (opcional), **comisión por defecto** (0–100 %) y
  activo. El nombre es único por grupo (sin distinguir mayúsculas).
- **Asignación**: la ficha de cliente incluye un desplegable «Comercial / agente (opcional)» alimentado
  por los comerciales activos; el cliente guarda `ComercialId`.
- **Pantalla**: *Datos maestros → Comerciales / Agentes* (crear, editar, activar/desactivar, borrar).

### API

- `GET /comerciales?soloActivos=` — lista los comerciales del grupo.
- `POST /comerciales`, `PUT /comerciales/{id}`, `DELETE /comerciales/{id}`.

Migración `Comerciales` (tabla `comercial` y columna `cliente.comercial_id`).

## Agricultores / socios

Maestro de **agricultores y socios** del grupo: el origen de la cadena agro-comercial. Es la persona
(física o jurídica) que **entrega mercancía** a la empresa para su manipulado y comercialización. A él se
le recepciona género, se le pagan **anticipos** y se le **liquida** el resultado de la venta (módulos que
se apoyarán en este maestro). Se modela como agregado propio, en paralelo a Cliente y Proveedor, para que
un mismo NIF pueda ser a la vez agricultor y, p. ej., cliente sin duplicar su identidad (`SujetoId`).

- **Entidad `Agricultor`** (por grupo):
  - Datos fiscales: nombre (obligatorio), NIF (texto, opcional), email, dirección e **IBAN** (para
    abonarle anticipos y liquidaciones).
  - **IRPF agrario por defecto** (0–60 %), que se prerrellenará en anticipos y liquidaciones.
  - **Código** único por grupo (autonumerado y editable), parte significativa de la cuenta contable con
    **raíz 400** (acreedor por compra de mercancía agrícola): el código `7` → cuenta `40000007`.
  - Condición de **socio**: casilla «Es socio» + **número de socio** y **fecha de alta**. Un agricultor
    no socio solo entrega género; el socio pertenece a la cooperativa/S.A.T.
  - Clasificación opcional por **actividad de negocio** (visibilidad por área, igual que proveedores).
- **Pantalla**: *Datos maestros → Agricultores / Socios* (crear, editar, activar/desactivar, borrar) con
  búsqueda por nombre, código, NIF, nº de socio o email.

### API

- `GET /agricultores` — lista los agricultores activos del grupo (filtrado por actividad visible).
- `GET /agricultores/buscar?texto=&incluirInactivos=&pagina=&tamanoPagina=` — búsqueda paginada.
- `GET /agricultores/{id}` · `GET /agricultores/siguiente-codigo`.
- `POST /agricultores`, `PUT /agricultores/{id}`, `DELETE /agricultores/{id}`.

Migración `Agricultores` (tabla `agricultor`, con `es_socio`, `numero_socio`, `fecha_alta` e índice único
`ux_agricultor_grupo_codigo`).

## Zonas / rutas de reparto

Maestro de **zonas o rutas de reparto** del grupo para organizar la entrega a clientes. Es una pieza
general de logística comercial (clasificar clientes por geografía o por ruta de camión).

- **Entidad `ZonaReparto`** (por grupo): nombre único, código corto opcional, **día de reparto** opcional
  (1 = lunes … 7 = domingo), **orden** para secuenciar las paradas y estado activo.
- **Asignación**: la ficha de cliente guarda `ZonaRepartoId` (desplegable «Zona/ruta de reparto»).
- **Pantalla**: *Datos maestros → Zonas / rutas de reparto*. El listado se ordena por orden y luego nombre.

### API

- `GET /zonas-reparto?soloActivas=` — lista las zonas/rutas (ordenadas por orden y nombre).
- `POST /zonas-reparto`, `PUT /zonas-reparto/{id}`, `DELETE /zonas-reparto/{id}`.

Migración `ZonasReparto` (tabla `zona_reparto` y columna `cliente.zona_reparto_id`).

## Transportistas

Maestro de **transportistas** (agencias/empresas de transporte) del grupo, para elegir quién reparte en
albaranes, envíos y cartas de porte, y asignar un transportista **habitual** a cada cliente.

- **Entidad `Transportista`** (por grupo): nombre único, código corto opcional (p. ej. «SEUR»), NIF,
  teléfono, email y estado activo.
- **Asignación**: la ficha de cliente guarda `TransportistaHabitualId` (desplegable «Transportista habitual»).
- **Pantalla**: *Datos maestros → Transportistas*.

### API

- `GET /transportistas?soloActivos=` · `POST /transportistas` · `PUT /transportistas/{id}` · `DELETE /transportistas/{id}`.

Migración `Transportistas` (tabla `transportista` y columna `cliente.transportista_habitual_id`).
