# Módulo Terceros

Gestiona **clientes y proveedores** de cada empresa (ambos multiempresa, con RLS).

Gestión de **clientes** de cada empresa. Es el primer módulo puramente multiempresa (todo su dato
lleva `empresa_id`, con filtro global y RLS).

## Modelo

`Cliente` { Nombre (obligatorio; razón social, común a las fichas del mismo NIF), **NombreComercial**
(propio de la ficha), NifFiscal (opcional, texto — admite clientes extranjeros), Email,
Direccion, PorcentajeIrpfDefecto (0–60 %, se prerrellena al facturar), **RecargoEquivalencia**
(minorista: todas sus facturas, tickets y rectificativas llevan el recargo; ver `facturacion.md`), **MandatoReferencia /
MandatoFecha** (opcionales, para domiciliar sus recibos en una remesa SEPA; el IBAN es una cuenta del
sujeto, ver «Cuentas bancarias del tercero (T4a)»), **Tipo** (categoría
opcional del cliente, usada por las reglas de contabilización), Activo }. El proveedor incorpora
igualmente un campo **Tipo** (categoría para elegir la cuenta de gasto).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/clientes` | JWT + empresa | Lista los clientes activos. |
| `GET` | `/clientes/buscar` | JWT + empresa | Búsqueda paginada de clientes: `texto` (nombre/código/NIF/NIF-IVA/email), `incluirInactivos`, `pagina`, `tamanoPagina`. |
| `GET` | `/proveedores/buscar` | JWT + empresa | Búsqueda paginada de proveedores (mismos parámetros). |
| `GET` | `/clientes/{id}` | JWT + empresa | Obtiene un cliente. |
| `POST` | `/clientes` | permiso `cliente.gestionar` | Crea un cliente. **201** |
| `PUT` | `/clientes/{id}` | permiso `cliente.gestionar` | Actualiza un cliente. |
| `POST` | `/clientes/importar` | permiso `cliente.gestionar` | Importa clientes desde CSV. |

**Facturar a** (`Cliente.FacturarAId`): el cliente que paga lo que recibe este; vacío, él mismo. No puede estar de baja ni ser potencial al ponerlo, ni facturarse a su vez a otro
(`cliente.facturar_a_en_cadena`). `GET /clientes/{id}/facturados` da los clientes cuyas entregas se le facturan. Qué toma cada documento de uno y de otro está en «Se entrega a uno y se
factura a otro» de `ventas.md`.

## Importación CSV

`POST /clientes/importar` con `{ contenido, previsualizar }` da de alta clientes por lotes. El lector
(`AlxorCore.Api.Comun.LectorCsv`) detecta el separador (`;`, `,` o tabulador) y respeta los campos
entrecomillados; las columnas se reconocen por nombre (p. ej. *nombre/razón social*, *nif/cif/dni*,
*email*, *irpf*, *codigo*, *nombre comercial/alias*, *nif iva/vat*, *pais*). Cada fila se valida con las
mismas reglas que el alta manual (también el NIF, ver «Alta de tercero = sujeto + rol») y el código no
puede repetirse ni en el lote ni en la base. En **previsualización** valida sin crear y devuelve las filas con error (número de
línea + motivo); al **confirmar** crea las válidas en una transacción. La de artículos es más completa: también
los cambia y lee Excel (ver `catalogo.md`, A8b).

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
**FormaPago** (medio de pago habitual: transferencia, domiciliación, efectivo, tarjeta, pagaré,
confirming, cheque, compensación u otro; decide en qué fichero se le paga un gasto cuya forma no dice
medio, ver [formas de pago](formas-pago.md)), Activo }. CRUD en `/proveedores` (escritura con permiso `gasto.gestionar`). Los
usa el módulo Gastos para enlazar cada gasto a un proveedor y copiar su nombre y su NIF.

`ClaveRetencion` (opcional, columna `clave_retencion`) es la clave con la que se declara lo que se le
retiene: `G01`…`G03`, `H01`…`H04` (111 y 190) o `ARR` (alquiler, 115); vacía equivale a G01. Una
clave que no existe da 400 `retencion.clave_invalida`. Ver
[modelos de retenciones](modelos-retenciones-irpf.md).

La ficha lleva además sus **condiciones de compra** y su **parte fiscal** (T5a, sección siguiente) y, si
es acreedor, su **tipo de acreedor** con la propuesta fiscal (T5b).

## Proveedor: condiciones de compra y parte fiscal (T5a)

La ficha de proveedor guarda cómo se le compra y cómo tributa lo que se le compra. Los gastos, los
pedidos de compra, el 347 y el SII lo toman de aquí.

### Condiciones de compra

| Dato | Campo | Reglas |
|---|---|---|
| Descuento por pronto pago | `DescuentoProntoPago` | de 0 a 100 %, con 2 decimales (`proveedor.pronto_pago_invalido`) |
| Portes | `Portes` | `NoAplica` · `Pagados` (los paga el proveedor) · `Debidos` (los pagamos nosotros) (`proveedor.portes_invalidos`) |
| Incoterm | `Incoterm` | Incoterm 2020, en mayúsculas; vacío = ninguno (`proveedor.incoterm_invalido`) |
| Transportista habitual | `TransportistaHabitualId` | del maestro de transportistas; vacío = ninguno |
| Plazo de entrega | `PlazoEntregaDias` | días de 0 a 365; vacío = sin indicar (`proveedor.plazo_entrega_invalido`) |
| Pedido mínimo | `PedidoMinimo` | importe ≥ 0; 0 se guarda como «sin mínimo» (`proveedor.pedido_minimo_invalido`) |
| Divisa | `Divisa` | en la que se le compra, con dos decimales; vacía = euros (`proveedor.divisa`) |
| Idioma | `Idioma` | en el que se le envían los documentos; vacío = español |
| Observaciones para pedidos | `ObservacionesDocumentos` | hasta 1000 caracteres; se proponen en sus pedidos de compra |
| Observaciones internas | `Observaciones` | hasta 2000 caracteres; no salen en ningún documento |

### Parte fiscal

| Dato | Campo | Reglas |
|---|---|---|
| Régimen de IVA | `RegimenIva` | `General` · `Intracomunitario` · `Importacion` · `Exento` · `InversionSujetoPasivo` · `Agricultura` (REAGP) |
| IVA por defecto | `CodigoIvaDefecto` | un código del catálogo de **Tipos de IVA** de la empresa (`proveedor.iva_desconocido` si no existe; `proveedor.iva_defecto_invalido` si no tiene forma de código) |
| Criterio de caja | `CriterioCaja` | régimen especial del criterio de caja (RECC) del proveedor |
| Excluir del 347 | `ExcluirModelo347` | sus facturas no entran en el modelo 347 |

Coherencias que se comprueban al guardar:

- **Intracomunitario:** NIF-IVA y un país de la UE distinto de España (`proveedor.regimen_intracomunitario`).
- **Importación:** fuera del territorio IVA: fuera de la UE, o Canarias, Ceuta o Melilla por código
  postal 35, 38, 51 o 52 (`proveedor.regimen_importacion`). La regla es `PaisesUe.FueraDelTerritorioIva`,
  la misma que usa el régimen de exportación del cliente.
- **Agricultura (REAGP):** un agricultor, ganadero o pescador de la península o Baleares
  (`proveedor.regimen_agricultura`).
- **Criterio de caja:** solo con régimen general y un proveedor español (`proveedor.criterio_caja`).
- Si algo falla, la ficha no cambia nada.

### Qué toman los documentos

| Documento | Lo que se deja vacío se toma de la ficha |
|---|---|
| Gasto (`POST /gastos`) | el **IVA** (`IvaDeCompra`, ver abajo) y la **retención de IRPF** (`PorcentajeIrpf` ahora es opcional: sin enviar = la de la ficha; un `0` explícito = sin retención) |
| Pedido de compra (`POST /compras/pedidos`) | Incoterm, portes, transportista (con su nombre del maestro), observaciones, divisa y entrega prevista según su plazo |
| Factura de un pedido (React y clásica) | la pantalla propone el IVA y la retención de la ficha |

**IVA que se propone en un gasto** (`Gastos.Aplicacion.IvaDeCompra`):

| Régimen | IVA propuesto |
|---|---|
| General | su IVA por defecto; sin él, el general de la empresa |
| Intracomunitario | `INTRA` (clase Intracomunitario) |
| Importación | `NOSUJETO`: la factura del proveedor extranjero no lleva IVA español; el IVA de la importación va en el DUA |
| Exento | `IVA0` |
| Inversión del sujeto pasivo | `ISP` |
| Agricultura | `REAGP12` (o `REAGP105` si es su IVA por defecto) |

Fuera del régimen general, su IVA por defecto solo manda si es de la **clase** del régimen. Si no, se
toma el tipo estándar de esa clase y, si la empresa lo desactivó, el primero activo. Si la empresa no
tiene ningún tipo activo de esa clase, el gasto se rechaza con `gasto.regimen_iva_sin_tipo`, que dice
qué crear o reactivar en Tipos de IVA. `IIvaPorClase` elige el estándar por el orden del catálogo
(antes, por orden alfabético; para el REAGP salía el 10,5 % en vez del 12 %).

En el pedido de compra, los portes `NoAplica`, un Incoterm `null` y un transportista sin id ni nombre
significan «lo de la ficha». Un Incoterm o unas observaciones vacíos (`""`) quedan vacíos. Un
transportista indicado manda: si llega solo con id, su nombre se busca en el maestro. Un transportista
habitual que ya no existe en el maestro se descarta.

### Otros usos

- **Modelo 347:** las compras a un proveedor «Excluir del modelo 347» quedan fuera y se cuentan en
  `DocumentosExcluidosFicha`, igual que con los clientes.
- **SII de recibidas:** la clave de régimen (`ClaveRegimenEspecialOTrascendencia`) sale de la ficha:
  `07` criterio de caja, `09` adquisición intracomunitaria, `02` REAGP y `01` en otro caso
  (`FacturasRecibidas.ClaveRegimen`).
- **Importación CSV** (`POST /proveedores/importar`): admite `observaciones`, `observaciones documentos`,
  `pronto pago`, `portes`, `incoterm`, `plazo entrega`, `pedido minimo`, `regimen iva` (general,
  intracomunitario, importación, exento, ISP, REAGP/agricultura), `iva` (21, 10 %, IVA10, INTRA,
  REAGP12…), `criterio caja` y `excluir 347`. Una fila incoherente lleva su error.

### Pantallas

- **Ficha React:**
  - **Compra y pago**: además del medio y la forma de pago y el límite de crédito, pronto pago,
    pedido mínimo, portes, Incoterm, plazo de entrega y transportista habitual;
  - **Fiscal**: régimen de IVA, IVA por defecto (solo los tipos de la clase del régimen; en el general,
    los españoles), retención y clave, criterio de caja (solo en régimen general) y excluir del 347. Al
    cambiar de régimen se descarta un IVA por defecto que ya no encaja;
  - pestaña **Notas** con las dos observaciones;
  - la validación local (pronto pago, plazo y pedido mínimo) y los errores del servidor llevan a su pestaña.
- **Gasto React:** el IVA se elige del catálogo de la empresa (antes solo 21/10/4/0), sin los tipos que
  solo sirven para vender. Al elegir el proveedor se proponen su IVA y su retención, también un 0.
- **Pedido de compra React:** la cabecera lleva portes, Incoterm, transportista y observaciones, que se
  rellenan con los del proveedor. Muestra la entrega prevista (fecha + plazo) y avisa si el pedido no
  llega a su mínimo. El detalle enseña la cabecera. Al facturar se proponen el IVA y la retención de la ficha.
- **UI clásica:**
  - el gasto propone IVA y retención del proveedor;
  - la factura de un pedido, también;
  - el pedido enseña las condiciones que tomará de la ficha y pide confirmación si no llega al mínimo.
  - La ficha de proveedor que abre la interfaz clásica es ya la React (T5c), con todos estos campos.

### Persistencia y tests

- **Persistencia:** la tabla `terceros.proveedor` gana estas columnas:
  - `descuento_pronto_pago` numeric(5,2);
  - `portes` (texto, `NoAplica` en los que ya existían);
  - `incoterm`, `transportista_habitual_id`, `plazo_entrega_dias`;
  - `pedido_minimo` numeric(14,2);
  - `observaciones_documentos`, `observaciones`;
  - `regimen_iva` (texto, `General`), `codigo_iva_defecto`;
  - `criterio_caja`, `excluir_modelo_347`.

  Migración `ProveedorCompraFiscal`, probada ida y vuelta.
- **Unitarios:**
  - `ProveedorCompraFiscalTests` (29: rangos, normalización, coherencia de cada régimen, no cambia nada si algo falla);
  - `IvaDeCompraTests` (16);
  - `SiiRecibidasTests` (clave de régimen por proveedor).
- **Integración:** `ProveedorCompraFiscalTests` (18):
  - ficha y PUT parcial;
  - 400 con su código;
  - IVA desconocido al crear y al editar;
  - gasto con el IVA de la ficha o del régimen, y el explícito manda;
  - IRPF de la ficha y 0 explícito;
  - régimen sin tipo activo;
  - pedido que hereda y explícito que manda;
  - 347;
  - SII 07/09;
  - importación CSV.
- **React:**
  - `fichas-terceros.test.tsx`: pestañas, envío de todo, régimen que filtra el IVA y quita el criterio de caja, plazo fuera de rango;
  - `proveedor-compra.test.tsx`: regla de IVA, gasto, pedido con condiciones y mínimo, factura del pedido.
- **UI clásica:** `clasica/proveedorCompra.test.ts`.

## Acreedores: tipo y propuesta fiscal (T5b)

Un acreedor (proveedor con `EsAcreedor`, cuenta 410) lleva ahora su **tipo**: qué le presta a la
empresa. El tipo clasifica los acreedores en la lista y, al elegirlo, **propone su parte fiscal**:
régimen e IVA por defecto, retención de IRPF y su clave. Es una propuesta: lo que se cambie a mano en
la pestaña Fiscal manda.

### Catálogo

`TipoAcreedor` y `TiposAcreedor.Catalogo` (dominio de Terceros):

| Tipo (`TipoAcreedor`) | Nombre | Cuenta de gasto | Régimen / IVA | Retención persona física | Retención sociedad | Clave |
|---|---|---|---|---|---|---|
| `Servicios` | Servicios | 629 | General | 0 | 0 | — |
| `Profesional` | Profesional independiente | 623 | General | 15 % | 0 | G01 |
| `Arrendador` | Arrendador de inmueble | 621 | General | 19 % | 19 % | ARR (115) |
| `Suministros` | Suministros | 628 | General | 0 | 0 | — |
| `Transportista` | Transportista | 624 | General | 0 | 0 | — |
| `Comisionista` | Comisionista o agente comercial | 623 | General | 15 % | 0 | G01 |
| `Aseguradora` | Aseguradora | 625 | Exento | 0 | 0 | — |
| `Financiera` | Entidad financiera | 626 | Exento | 0 | 0 | — |
| `Administracion` | Administración pública | 631 | General, IVA `NOSUJETO` | 0 | 0 | — |

- **Persona física o sociedad** (`TiposAcreedor.RetieneComoPersonaFisica`): se aplica la retención de
  persona física con un NIF de DNI, NIE o K/L/M, y con el de una entidad en atribución de rentas (CIF
  que empieza por E, comunidad de bienes, o J, sociedad civil). Con el de una sociedad, sin NIF o con
  uno extranjero se aplica la de sociedad.
- Sin retención no se propone clave. Al transportista autónomo en módulos se le retiene el 1 % (H04):
  lo dice la descripción del tipo, pero no se propone porque depende de su régimen de IRPF.
- La **cuenta de gasto** es orientativa: hoy se muestra en la ficha («su gasto suele ir a la cuenta
  623»). Los gastos se siguen contabilizando por su categoría y las reglas de contabilización; usarla
  como cuenta por defecto llega con las condiciones por empresa (T6).

### Reglas

- El tipo solo se guarda en un acreedor: si se desmarca «Acreedor», el tipo se borra
  (`Proveedor.EstablecerAcreedor`). Un proveedor no acreedor que llega con tipo lo ignora.
- Un tipo fuera del catálogo da 400 `proveedor.tipo_acreedor_invalido` y la ficha no cambia. Un texto
  que no es un tipo («Fontanero») da 400 `peticion.json_invalido`.
- El PUT de la ficha sigue siendo parcial: si no se envía `tipoAcreedor`, se conserva.

### API

- `GET /proveedores/tipos-acreedor` (permiso `compra.leer`): el catálogo con nombre, descripción,
  cuenta, régimen, IVA, retenciones y clave. Las dos pantallas calculan la propuesta con él.
- `ProveedorDto` y `DatosProveedor` llevan `tipoAcreedor` (`"Profesional"`, `"Arrendador"`…; `null` si no tiene).
- `GET /proveedores?clase=&tipoAcreedor=` y `GET /proveedores/buscar?clase=&tipoAcreedor=&texto=`:
  `clase` admite `proveedor` o `acreedor` (también en plural); otra cosa da 400
  `proveedor.clase_invalida`. `tipoAcreedor` deja solo los acreedores de ese tipo.
- **Importación CSV** (`POST /proveedores/importar`): columnas `tipo acreedor` (servicios, profesional,
  arrendador o alquiler, suministros, transportista, comisionista o agente, aseguradora o seguros,
  financiera o banco, administración), `acreedor` (sí/no) y `clave retencion`. Una fila con tipo es
  acreedor aunque no lo diga. Las columnas de IRPF (`irpf` o `retencion`), clave, régimen e IVA que
  vengan vacías toman la propuesta del tipo; las que traen valor mandan. Un tipo desconocido es un error
  de esa fila.

### Pantallas

- **React:**
  - nueva entrada **Acreedores** en el menú (`/acreedores`): la misma lista de proveedores filtrada.
    La lista lleva un selector «Todos · Proveedores · Acreedores» con sus cuentas y, en acreedores, un
    filtro por tipo;
  - la columna Clase dice «Acreedor · Profesional independiente»; el buscador también encuentra por tipo;
  - desde Acreedores, «+ Nuevo acreedor» abre la ficha ya marcada como acreedor;
  - en la pestaña **Datos**, junto a la casilla «Acreedor», el desplegable **Tipo de acreedor**. Al
    elegirlo rellena la pestaña Fiscal y lo dice en una nota: «Propuesto en Fiscal: Retención del 15 %
    (G01) · IVA general. Su gasto suele ir a la cuenta 623.»;
  - el antiguo «Tipo de proveedor» (maestro de tipos de tercero) se llama ahora **Categoría (tipo de
    tercero)**, para no confundirlo.
- **UI clásica:** la lista de proveedores filtra por clase y por tipo de acreedor, y la etiqueta de
  clase muestra el tipo. Su ficha es la React (T5c), que lo edita.
- **Datos demo:** la asesora es un acreedor profesional (15 %, G01). Se añaden un arrendador (Inmuebles
  Ruzafa, 19 %, ARR), cuyos alquileres llevan su retención, y una eléctrica (Suministros).

### Persistencia y tests

- Columna `tipo_acreedor` (texto, hasta 20, nula) en `terceros.proveedor`. Migración
  `ProveedorTipoAcreedor`, probada ida y vuelta.
- **Unitarios:** `TipoAcreedorTests` (catálogo, cuentas, persona física o sociedad, propuestas, tipo que
  se borra al dejar de ser acreedor, tipo inválido).
- **Integración:**
  - `AcreedoresTests`: catálogo, ficha y PUT parcial, tipo inválido, filtros de lista y búsqueda,
    importación con propuesta;
  - `ProveedorCompraFiscalTests`: una empresa que aún no ha abierto Tipos de IVA acepta los códigos estándar.
- **React:**
  - `acreedores.test.ts`: regla de persona física y texto de la propuesta;
  - `fichas-terceros.test.tsx`: propuesta al elegir el tipo, sociedad sin retención, aseguradora
    exenta, desmarcar quita el tipo, lista de acreedores con filtro y alta.

## Ficha completa: subcuenta, campos personalizados y obligatorios (T5c)

La ficha React de cliente y la de proveedor/acreedor guardan ya todo lo que guardaba la clásica.

### Un componente por ficha

`FichaCliente` y `FichaProveedor` (en `frontend/src/pages/`) son la ficha entera: sus pestañas, sus
maestros (comerciales, tarifas, formas de pago…), sus comprobaciones y el guardado. La lista solo las
abre:

- `cliente` / `proveedor`: el tercero a editar, o `null` para un alta (`acreedor` la abre marcada como acreedor);
- `onGuardado(tercero, mensaje)`: se guardó y se cierra («Cliente guardado.», «Acreedor dado de alta.»);
- `onCambio()`: algo quedó guardado aunque la ficha siga abierta (un alta con un fallo después).

Así la misma ficha sirve a la lista y a la interfaz clásica.

### Subcuenta contable (pestaña Fiscal → Contabilidad)

| Situación | Qué enseña | Al guardar |
|---|---|---|
| Contabilidad simple | la raíz común (430, 400, 410), de solo lectura: «Contabilidad simple: todos los clientes van a la 430.» | nada |
| Completa, con subcuenta | la suya, editable | si se cambia: `PUT /contabilidad/subcuenta` con la nueva («Pasa de la 43000012 a la 43000099…»); si cambia la razón social, se renombra |
| Completa, sin subcuenta (o alta) | la siguiente libre: «Se asigna al guardar.» | se asigna; si no se tocó, la numera el servidor (la propuesta pudo ocuparse) |
| Sin permiso `contabilidad.gestionar` | la suya, de solo lectura | nada |
| Sin permiso `contabilidad.leer` | no sale la sección | nada |

- El proveedor usa el tipo contable `Proveedor` (400) y el acreedor `Acreedor` (410). Si un proveedor
  con la 40000003 pasa a acreedor, se le propone la siguiente 410 y la ficha lo dice; la 40000003 se
  queda en el plan con sus apuntes.
- Solo dígitos y hasta 12 (si no, no deja guardar y lleva a Fiscal). La subcuenta de otro tercero la
  rechaza el servidor (`subcuenta.de_otro_tercero`) y la ficha sigue abierta en Fiscal.

### Datos adicionales (campos personalizados)

Si la empresa tiene campos personalizados activos para clientes o proveedores (Ajustes → Campos
personalizados), la ficha gana la pestaña **Datos adicionales**: un control por campo según su tipo
(texto, texto largo, número, fecha, sí/no, lista). Se cargan con su valor
(`GET /personalizacion/valores/{cliente|proveedor}/{id}`; en un alta, `GET /personalizacion/campos`) y
se guardan cuando el tercero ya tiene id (`PUT /personalizacion/valores/...`). Un obligatorio vacío o
un número mal escrito no deja guardar y lleva a esa pestaña.

### Campos de serie que exige la empresa

Lo que la empresa marca obligatorio en Personalización (`GET /personalizacion/estandar?entidad=`) sale
con un asterisco rojo, y falta uno y no deja guardar:

| Clave | Campo | Pestaña |
|---|---|---|
| `nif` | NIF (vale el NIF-IVA de uno de fuera) | Datos |
| `tipo` | Tipo de cliente / Categoría | Datos |
| `email` | Email de facturación / Email | Contacto |
| `forma_pago` | Forma de pago | Comercial (cliente) · Compra y pago (proveedor) |
| `iban` | una cuenta predeterminada para cobros (cliente) o pagos (proveedor) | Bancos |

El mensaje es el del servidor: «El campo «Email» es obligatorio en esta empresa.» La API los comprueba igual.

### Orden del guardado

1. Comprobaciones locales (nombre, NIF, rangos, contacto, bancos, mandato, obligatorios, subcuenta, datos adicionales).
2. Cuentas del sujeto (al editar) y la ficha (`POST`/`PUT`).
3. Cuentas (en un alta), riesgo (cliente), contacto del sujeto.
4. Subcuenta contable y datos adicionales.
5. Mandato en edición (cliente).

Si falla un paso después del alta, la ficha queda abierta como existente y dice qué falta («Cliente dado
de alta, pero falta corregir su subcuenta contable: …»).

### Tests

- React `ficha-completa.test.tsx` (15): subcuenta en cada situación (cambiar, no tocar, renombrar, alta,
  simple, sin permiso, sin acceso, letras, de otro tercero, proveedor que pasa a acreedor), datos
  adicionales (valores, obligatorio, alta, sin campos) y obligatorios de serie (email en Contacto, forma de pago en Comercial).
- Integración `SubcuentasTercerosEndpointsTests`: la subcuenta de otro tercero no se le quita.

### La interfaz clásica abre esta ficha (T5c (2))

La clásica ya no tiene ficha propia de cliente ni de proveedor: «Editar», «+ Nuevo cliente», «+ Nuevo
proveedor» y las acciones de ⌘K abren la ficha React encima de su pantalla, en un marco a pantalla
completa (`/app/ficha/cliente/{id|nuevo}`, `/app/ficha/proveedor/{id|nuevo}`). Con la lista de
proveedores filtrada en «Acreedores», el alta nace como acreedor (`?acreedor=1`).

- **Sesión.** La clásica escribe su sesión (token, usuario y empresa) en la clave de `localStorage` que
  lee la app React (`alxor.sesion`) y, al cerrar, la deja como estaba (la de la app React, si había una
  abierta en otra pestaña, o ninguna).
- **Avisos.** La ficha avisa a la clásica con `postMessage` (`{tipo:"alxor.ficha", accion, mensaje, id}`),
  y la clásica solo atiende los de su propio origen y de ese marco:

  | Acción | Cuándo | Qué hace la clásica |
  |---|---|---|
  | `guardada` | se guardó y se cierra | quita el marco, enseña el mensaje («Cliente guardado.») y refresca la lista |
  | `cambio` | algo quedó guardado con la ficha abierta | refresca la lista al cerrar |
  | `cerrada` | Cancelar, ✕ o Escape | quita el marco (y refresca si hubo `cambio`) |
  | `sin-sesion` | la ficha no encuentra sesión | quita el marco y avisa de que la sesión ha caducado |

- **Lista.** Se refresca en la misma página y con los mismos filtros, y vuelve a pedir las subcuentas
  (columna «Cuenta»).
- **Retirado de la clásica:** `modalCliente`, `modalProveedor` y lo que solo usaban ellas (propuesta de
  código y cuenta, desplegable de tipo de tercero, marcas de obligatorios de cliente y proveedor). Los
  campos que solo existían allí (subcuenta, campos personalizados, obligatorios) están en la React desde
  T5c (1).
- **Abierta sola** en el navegador (`/app/ficha/cliente/{id}`), al cerrar o guardar vuelve a la lista
  React (Clientes, Proveedores o Acreedores).
- **Tests:** clásica `fichaReact.test.ts` (5): Editar y Nuevo abren el marco con la sesión, guardar cierra,
  avisa y refresca la cuenta, alta de acreedor, mensajes ajenos ignorados, refresco solo si hubo cambio,
  sesión caducada, ⌘K; React `ficha-embebida.test.tsx` (8); integración `SeguridadEndpointsTests` (+1,
  `SAMEORIGIN` y `frame-ancestors 'self'`).

## Bajas de cliente y proveedor (T6a)

Un cliente o proveedor que ya no se usa **se da de baja**; solo **se elimina** si nunca se ha usado.

- **Dar de baja** (`POST /clientes/{id}/baja`, `POST /proveedores/{id}/baja`): `Activo = false` y
  `FechaBaja` = ahora. Sale de las listas y búsquedas por defecto y **no se le hacen documentos nuevos**:
  el servidor responde `409 cliente.de_baja` / `proveedor.de_baja` («… está dado de baja: reactívalo en
  su ficha para venderle / comprarle») al crear factura (salvo la de un pedido ya servido), ticket,
  pedido de venta, presupuesto, conversión de presupuesto, factura periódica, gasto y pedido de compra.
  Las facturas periódicas de un cliente de baja dejan de generarse. Todo su histórico se conserva.
- **Reactivar** (`POST …/{id}/reactivar`): vuelve a estar de alta y se borra la fecha de baja.
- **Eliminar** (`DELETE /clientes/{id}`, `DELETE /proveedores/{id}`): solo si el tercero **no aparece en
  ningún documento de ninguna empresa del grupo**. Si se puede, borra la ficha, sus condiciones en todas
  las empresas y suelta su subcuenta contable si no tiene apuntes (queda en el plan, libre para otro).
  Si no, `409 cliente.en_uso` / `proveedor.en_uso` con el motivo: «No se puede eliminar el cliente porque
  ya tiene facturas. Puedes darlo de baja: …». Las tres respuestas devuelven `{ id, eliminado, activo }`.
- **Permisos:** los mismos que el alta (`cliente.gestionar`; proveedores, `gasto.gestionar`).
- **Listas:** `GET /clientes` y `GET /proveedores` (y sus `/buscar`) devuelven solo los de alta;
  `?incluirInactivos=true` añade los de baja.
- **Ficha:** `FechaBaja`, `CreadoEn` y `ActualizadoEn` viajan en `ClienteDto` y `ProveedorDto`.

### Cómo se sabe si está en uso

- `ReferenciasRegistros.Mapa` (`AlxorCore.Api/Comun/ComprobadorUso.cs`) lista, por tipo de registro,
  cada columna que lo referencia y cómo se dice en el mensaje (`facturacion.factura.cliente_id` →
  «facturas», `gastos.gasto.proveedor_id` → «facturas de gasto»…). `Propias` son las tablas que se
  borran con él (avales e historial de límite por cascada, condiciones por empresa a mano).
- La función SQL `public.alxor_en_uso(text[], uuid)` recorre **todas las empresas del grupo** (fija
  `app.empresa_actual` en cada una, para pasar la seguridad por filas, y la restaura) y devuelve la
  primera referencia que encuentra. La subcuenta de `contabilidad.cuenta` solo cuenta si tiene apuntes.
  `public.alxor_soltar_tercero(uuid)` quita el tercero de sus subcuentas sin apuntes.
- **Guardia:** la prueba `Toda_columna_que_referencia_a_un_cliente_o_proveedor_esta_en_el_mapa` lee el
  catálogo de la base de datos y falla si una columna `cliente_id`, `*_cliente_id`, `proveedor_id`,
  `proveedor_habitual_id` o `tercero_id` no está en el mapa (o el mapa nombra una que ya no existe). Un
  módulo nuevo que referencie terceros tiene que añadirse al mapa.
- Migraciones: `FuncionEnUso` (Organización: las dos funciones) y `FechaBajaTerceros` (Terceros: columna
  `fecha_baja` en `cliente` y `proveedor`).

### Pantallas

- **Ficha React** (cliente, proveedor y acreedor): en el pie, a la izquierda y con menos peso que
  Guardar, **Dar de baja** (o **Reactivar**) y **Eliminar**. Dar de baja y eliminar piden confirmación
  (encima de la ficha; Escape cierra solo la confirmación). Si al eliminar ya tiene documentos, explica
  cuáles y ofrece darlo de baja. Tras la baja o la reactivación la ficha sigue abierta, sin perder lo que
  se esté editando, con la marca «De baja desde dd/mm/aaaa»; al eliminar se cierra. Sin el permiso no
  aparecen. Pestaña Notas → **Registro**: fecha de alta, última modificación y, si está de baja, fecha de
  baja (solo lectura).
- **Listas React** (Clientes, Proveedores, Acreedores): botón **Incluir bajas** (marca «De baja»).
- **Interfaz clásica:** filtro **Estado** («De alta» / «De alta y de baja») en Clientes y Proveedores y
  marca «De baja» con la fecha al pasar el ratón; el resumen de clientes cuenta los registrados y el % de
  alta. La baja se hace en la ficha (la React).

### Tests

- Unitarios: `ClienteTests` y `ProveedorTests` (baja con fecha, reactivar la borra).
- Integración `BajasTercerosTests` (7): baja y reactivación en listas y búsqueda; eliminar sin uso suelta
  la subcuenta; con facturas no se elimina (409 con motivo); de baja no admite factura, pedido ni
  presupuesto y reactivado sí; acreedor con gastos y proveedor sin uso; sin permiso 403 (y 401 sin
  sesión); la guardia del mapa.
- React `bajas-terceros.test.tsx` (12); clásica `bajasTerceros.test.ts` (3).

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
- `GET /sujetos/{id}/roles` — fichas del sujeto: `[{ rol, id, codigo, nombre, nombreComercial, activo }]`
  con `rol` = `cliente`, `proveedor`, `acreedor` (proveedor marcado como acreedor) o `agricultor`.
- `GET /sujetos/identificar?nif=&nifIva=&pais=` — valida un NIF con el país de la ficha y dice si ya
  es de un sujeto del grupo y en qué fichas se usa: `{ valido, mensaje, tipoPersona, tipoIdentificador,
  identificador, paisEmisor, sujeto, roles }`. Lo usa la ficha React para avisar antes de guardar.

### Persistencia y tests

- Esquema `terceros`, tabla `sujeto` (RLS por grupo); `cliente.sujeto_id` y `proveedor.sujeto_id`
  añadidos de forma **aditiva** (migración `SujetoRaizTerceros`), sin romper lo existente.
- **Unitarios**: validación y normalización de `Sujeto`, `NombreCompleto`, intracomunitario,
  vinculación de rol. **Integración**: alta, dedupe por identificador, conflicto 409, un mismo sujeto
  como cliente y proveedor, búsqueda y aislamiento por grupo.

## Alta de tercero = sujeto + rol (T1, decisión D4)

Desde T1, **cada** cliente, proveedor/acreedor y agricultor tiene su sujeto, sin pasos manuales: el
alta, la edición y la importación lo asignan solas (`IdentidadTerceros.AsignarAsync`).

- **Un NIF ⇒ un sujeto por grupo.** Si el NIF (o, a falta de él, el NIF-IVA) ya es de un sujeto, la
  ficha se cuelga de él; si no, se crea. Las fichas sin identificador tienen cada una su propio sujeto
  «sin identificar». El prefijo `ES` de un NIF-IVA español se quita (`ESB12345674` = `B12345674`).
- **La razón social y el NIF son del sujeto.** Al cambiarlos en una ficha se copian al sujeto y a las
  demás fichas del mismo NIF (y al revés: editar el sujeto en `PUT /sujetos/{id}` los copia a todas).
  Si el nombre llega igual que el que ya tenía, se conservan el nombre y los apellidos separados.
- **El nombre comercial es de cada ficha** (`nombre_comercial`, hasta 200). Distingue varias fichas
  del mismo NIF: dos plataformas de un mismo cliente, o el nombre con el que se conoce al proveedor.
  Entra en la búsqueda de clientes y proveedores.
- **Varias fichas del mismo rol pueden compartir NIF** (no se rechaza): cada una con su código, sus
  condiciones y su nombre comercial.
- **Corregir el NIF** de una ficha corrige su sujeto si es solo suyo; si el sujeto lo comparten otras
  fichas, la ficha pasa al sujeto del NIF nuevo (o a uno nuevo) y las demás no se tocan. Cambiar a un
  NIF que ya existe lleva la ficha a ese sujeto.
- **Tipo de persona**: lo dice el propio NIF (DNI, NIE y K/L/M → física; CIF → jurídica). Con un
  identificador extranjero no se deduce: se conserva el que tuviera el sujeto.

### Validación del NIF

`Nif.Clasificar` (Núcleo) comprueba la letra o el dígito de control de DNI, NIE, CIF y los NIF
especiales K, L y M. `IdentificacionFiscal.Clasificar` decide con el país de la ficha:

| Entrada | Resultado |
|---|---|
| NIF español válido, con o sin `ES` | `Nif` o `Nie`, país `ES` |
| Prefijo de otro Estado de la UE (`DE123…`, `FR…`; `GR` → `EL`) | `NifIva` de ese país |
| Ficha de otro país de la UE sin prefijo | `NifIva` del país de la ficha |
| Ficha de fuera de la UE | `Otro` |
| Ficha de España con un NIF que no cuadra | **400 `tercero.nif_invalido`**: «El NIF «X» no es válido: revisa la letra o el dígito de control. Si es un identificador de otro país, indica el país en la dirección.» |

El NIF se valida **al dar de alta y al cambiarlo**. Una ficha antigua con un NIF incorrecto se puede
seguir editando mientras no se toque el NIF.

### Relleno de las bases en uso

La migración `SujetoPorTercero` añade `nombre_comercial` a `cliente`, `proveedor` y `agricultor` y
ejecuta `VinculacionSujetos.Sentencias` con la RLS levantada (`RlsSql.ConTodasLasEmpresas`). Es
idempotente y solo toca las fichas sin sujeto:

1. Agrupa las fichas por grupo y NIF normalizado (sin separadores ni prefijo `ES`) y crea un sujeto
   por NIF que no lo tenga, con el nombre de la ficha más antigua. Clase y país se deducen del formato.
2. Cuelga cada ficha de su sujeto.
3. Las fichas sin NIF reciben su propio sujeto (con el mismo id que la ficha).
4. Si una ficha se llamaba distinto que su sujeto, ese nombre pasa a ser su **nombre comercial**: así,
   al editar una ficha del NIF compartido, las demás no pierden el nombre con el que se las conocía.

El relleno no comprueba la letra de control: los NIF incorrectos antiguos se vinculan igual.

### Ficha React

`Clientes` y `Proveedores` usan la ficha común `components/Ficha.tsx`: diálogo de altura fija con
pestañas (Datos · Contacto · Personas · Direcciones · Comercial o Compra y pago · Fiscal · Bancos; las
de contacto, desde T2), rejilla de campos y pie con
Cancelar y Guardar. Expone **todos** los campos de `DatosCliente` (28) y `DatosProveedor` (20), y los
envía todos al guardar. Mientras se escribe el NIF consulta `/sujetos/identificar`: marca el NIF
incorrecto en el campo y en la pestaña, y si el NIF ya está en otras fichas lo dice y ofrece su razón
social. Un error del servidor salta a la pestaña del campo afectado. La lista tiene buscador (código,
razón social, nombre comercial, NIF, población).

### Tests

- **Unitarios** (`IdentificacionFiscalTests`, `RolDeSujetoTests`, `NifClasificarTests`, `PaisesUeTests`):
  clases de NIF (K/L/M incluidos), NIF-IVA, países, `Sujeto.CrearDesde`/`Identificar`, nombre
  comercial y copia de identidad en los tres roles.
- **Integración** (`IdentidadTercerosTests`): alta con sujeto, proveedor que reutiliza el sujeto del
  cliente, renombrado compartido, dos clientes con el mismo NIF, corrección y cambio de NIF, NIF
  incorrecto rechazado en los tres roles, extranjeros y NIF-IVA, fichas sin NIF, ficha antigua con NIF
  incorrecto editable, `/sujetos/identificar` (y aislamiento por grupo), edición del sujeto, importación
  y el **relleno** de la migración (incluida su idempotencia).
- **React** (`fichas-terceros.test.tsx`): pestañas, cada dato en la suya, envío de todos los campos,
  NIF incorrecto, aviso de NIF compartido, salto a la pestaña del error y teclado.

## Condiciones por empresa (T6c1)

El cliente y el proveedor son maestros del **grupo**, pero cada empresa del grupo les cobra o les paga
a su manera (modelo Hispatec `ClientesEmpresas`/`ProveedoresEmpresa`). `CondicionesTerceroEmpresa`
guarda esa capa por empresa y tercero. Lo que se deja vacío lo toma de la ficha.

| Campo | Qué es | Quién lo usa |
| --- | --- | --- |
| `FormaPagoId` | Forma de cobro (cliente) o de pago (proveedor) en esta empresa | Factura y gasto (vencimientos, T6c2a) |
| `DiasVencimiento` (0 a 365) | Días hasta el vencimiento cuando la forma no los fija | Factura y gasto |
| `DiaPago1/2/3` (1 a 31, hasta tres) | Días de cobro o de pago del mes: cada vencimiento pasa al siguiente | Factura y gasto (`PlazosPago.Resolver`) |
| `CuentaBancariaSujetoId` | Cuenta del tercero (de su pestaña Bancos) por la que se le cobra o se le paga | Remesa SEPA y C19 (mandato de esa cuenta); transferencias y confirming (T6c2b) |
| `CuentaBancariaEmpresaId` | Banco propio por el que se le gira o se le paga | Remesas de cobro y de pago: solo entra en las de ese banco (T6c2b) |
| `TarifaId` (solo cliente) | Tarifa de venta en esta empresa ([tarifas.md](tarifas.md)) | `PreciosDeVenta` |
| `CuentaGasto` (solo proveedor) | Cuenta de gasto por defecto, grupos 6 o 2, de 3 a 12 dígitos, que exista o pueda darse de alta en el plan | Asiento del gasto y del albarán de compra (T6c2b) |

Lo que ya no está y por qué:

- **El IBAN suelto** se ha quitado: la cuenta es una de las del sujeto (T4a).
- **La cuenta contable** se ha quitado: la subcuenta es la de Contabilidad (T5c).
- **El día fijo** se ha quitado: pasa a ser el primer día de pago.

La migración `CondicionesEmpresaCompletas` traslada los datos así:

- **IBAN suelto.**
  - Si el sujeto ya tenía una cuenta con ese IBAN, las condiciones apuntan a ella.
  - Si no, se crea la cuenta en el sujeto (predeterminada para cobros o pagos si no tenía ninguna).
- **Cuenta contable.** Pasa a ser la subcuenta del tercero si se cumple todo esto:
  - el código empieza por 4 y tiene más de 4 dígitos;
  - la cuenta no es de otro tercero;
  - el tercero no tiene ya otra subcuenta.

Si una cuenta del sujeto se borra, las condiciones que la usaban la olvidan.

### Reglas

- **Días de pago.**
  - Se guardan sin repetir y ordenados.
  - El vencimiento se lleva al siguiente día indicado de ese mes. Si el mes es más corto, va a su último día.
  - Si no queda ningún día en el mes, pasa al primero del mes siguiente.
  - Lo que se cobra al contado **no se mueve**.
- **Qué días valen.** Sin días en las condiciones, valen el día fijo de la forma de pago y los días de la forma o de las condiciones.
- **Cuenta del tercero.**
  - Tiene que ser suya y estar activa: `condiciones.cuenta_tercero_ajena` o `condiciones.cuenta_tercero_inactiva`.
  - En la remesa, si la cuenta elegida tiene mandato, se usa ese mandato antes que el de la cuenta predeterminada.
  - En el Cuaderno 19 se carga en esa cuenta.
- **Banco propio.**
  - Tiene que ser una cuenta activa de la empresa: `condiciones.banco_propio_no_valido`.
  - En una remesa que se abona en otro banco, el vencimiento queda fuera con el motivo «se le cobra por {alias} ({IBAN}): va en una remesa de esa cuenta.».
- **Forma de pago.** Tiene que existir en la empresa: `condiciones.forma_pago_no_encontrada`.
- **Cuenta de gasto.**
  - Solo en proveedores: `condiciones.cuenta_gasto_solo_proveedor`.
  - Solo dígitos de los grupos 6 o 2: `condiciones.cuenta_gasto_invalida`.

### Remesa: banco de abono

- `POST /tesoreria/remesa` y `POST /tesoreria/cuaderno19` admiten `cuentaBancariaId`, que es la cuenta activa de la empresa en la que se abona.
  - Sin ella, el abono va al IBAN de los datos de cobro de la empresa.
  - La cuenta queda guardada en la remesa (`cuentaBancariaId`, `ibanAbono`), y su BIC va en el fichero.
  - Si la cuenta no es válida, la respuesta es `remesa.cuenta_abono_no_valida`.
- `GET /tesoreria/remesas/vencimientos?cuenta={id}` marca como no domiciliables los vencimientos que se cobran por otro banco.
  - Cada vencimiento trae `bancoPropioId` y `bancoPropio`.
- `GET /tesoreria/cuentas-bancarias/opciones` lista las cuentas de la empresa para elegir: alias, IBAN formateado, banco, predeterminada y activa.
  - No trae saldos.
  - Basta con estar autenticado en la empresa.

### API

- `GET /clientes/{id}/condiciones` (`cliente.leer`) y `GET /proveedores/{id}/condiciones` (`compra.leer`) devuelven las condiciones en la **empresa activa**.
  - `personalizadas: false` indica que aún no tiene ninguna.
- `PUT /clientes/{id}/condiciones` (`cliente.gestionar`) y `PUT /proveedores/{id}/condiciones` (`gasto.gestionar`) las guardan.
  - Cuerpo: `formaPagoId`, `diasVencimiento`, `diasPago[]`, `cuentaBancariaSujetoId`, `cuentaBancariaEmpresaId`, `cuentaGasto` y `tarifaId`.
  - La tarifa tiene que ser una de las que se ven en la empresa (`condiciones.tarifa_no_valida`) y solo la lleva un cliente
    (`condiciones.tarifa_solo_cliente`).
  - Si el tercero no existe, devuelve 404 `condiciones.tercero_no_encontrado`.
- Otros módulos las leen con `ICondicionesTerceros`, que está en el Núcleo:
  - `ClienteAsync` y `ProveedorAsync`;
  - `ClientesAsync` y `ProveedoresAsync`, por lotes.

### Pantallas

- **Fichas React de cliente y proveedor, pestaña «Empresa»** (después de Bancos).
  - **Cobro o pago en {empresa}**:
    - la forma, cuya opción vacía es «La de la ficha (…)»;
    - los días hasta el vencimiento;
    - los tres días del mes, con la nota de a qué días pasa cada vencimiento.
  - **Bancos**:
    - la cuenta del tercero, elegida entre sus cuentas activas guardadas; la opción vacía es «La predeterminada (IBAN)»;
    - el banco propio, con la nota de qué implica;
    - un aviso si la cuenta elegida se ha dado de baja.
  - **Precios** (solo cliente): la tarifa; la opción vacía es «La de la ficha (…)».
  - **Contabilidad** (solo proveedor): la cuenta de gasto, con la lista del plan (grupos 6 y 2) si se tiene `contabilidad.leer` y el nombre de la cuenta elegida.
  - **Series de los documentos**:
    - cliente: presupuesto, pedido, albarán, factura, rectificativa, ticket, devolución y reclamación;
    - proveedor: pedido y albarán de compra;
    - la opción vacía es «General». Ver [Series y numeración](numeracion-series.md). Se cambian con `empresa.ajustes`, y sin ese permiso se ven, pero no se tocan.
  - Se guarda con la ficha, después de la subcuenta y de los datos adicionales. Solo se envía lo que ha cambiado, y las series se ajustan con `/series/asignaciones`.
  - Sin el permiso de gestión, la pestaña se ve, pero no se puede tocar.
- **`/app/ficha/{cliente|proveedor}/{id}?pestana=empresa`** abre la ficha en esa pestaña. El botón «Condiciones» de las listas clásicas abre así la ficha React, y el modal antiguo se ha retirado.
- **Remesas, en React y en la clásica**:
  - selector «Banco de abono», que por defecto toma la cuenta predeterminada de la empresa;
  - marca del banco propio en cada cliente que lo tiene;
  - en el detalle, «abono en {IBAN}».

### Persistencia y tests

- **Migraciones.**
  - `terceros.condiciones_tercero_empresa`: `dia_pago_1/2/3`, `cuenta_bancaria_sujeto_id` (con índice), `cuenta_bancaria_empresa_id` y `cuenta_gasto`. Las crea `CondicionesEmpresaCompletas`, que traslada los datos y tiene `Down`.
  - `tesoreria.remesa_adeudos`: `cuenta_bancaria_id` e `iban_abono`, con la migración `RemesaCuentaAbono`.
- **Tests unitarios.**
  - `CondicionesTerceroTests` (13).
  - `VencimientoDiasPagoTests` (11), que incluye el caso de contado.
- **Tests de integración.**
  - `CondicionesTerceroEndpointsTests` (9).
  - `VencimientoDesdeCondicionesTests` (7): multiplazo con días de pago, contado y empresas distintas.
  - `CondicionesRemesaTests` (4): cuenta y mandato del overlay, exclusión por banco propio, IBAN de abono y C19.
  - `CuentasBancariasEndpointsTests` (+2).
- **Tests de React.**
  - `condiciones-empresa.test.tsx` (12).
  - `tesoreria2.test.tsx` (+1) y `ficha-embebida.test.tsx` (+1).
- **Tests de la interfaz clásica.** `condicionesEmpresa.test.ts` (5).

> El **plan contable, los asientos y la contabilización** son del módulo Contabilidad. Estas
> condiciones son la capa de terceros que alimenta los vencimientos y la tesorería. En T6c2, el lado
> pago las consume del mismo modo:
> - **T6c2a (hecho)**: los gastos tienen vencimientos con la forma, los días y los días de pago del
>   proveedor en la empresa; cartera de pago y previsión plazo a plazo. Ver
>   [Gastos · Vencimientos](gastos.md#vencimientos-t6c2a).
> - **T6c2b (hecho)**: transferencias y confirming pagan a la cuenta de sus condiciones, solo desde su
>   banco propio si lo tiene y nunca con los pagos bloqueados; la cuenta de gasto va al asiento del gasto
>   y del albarán de compra. Ver [Ficheros bancarios](ficheros-bancarios.md) y
>   [Contabilidad · Cuenta de gasto del proveedor](contabilidad.md#cuenta-de-gasto-del-proveedor-t6c2b).
>
> **La cuenta de gasto** se valida contra el plan: ha de existir en el plan de la empresa o en el plan
> básico, colgar de una cuenta suya o ser de una cuenta de tres dígitos del PGC de los grupos 2 o 6
> (`PlanGeneralContable`). Si no, 400 `condiciones.cuenta_gasto_fuera_del_plan`. Mal escrita (no son de
> 3 a 12 dígitos de los grupos 6 o 2), 400 `condiciones.cuenta_gasto_invalida`. El desplegable de la
> pestaña Empresa sale de `GET /contabilidad/cuentas-gasto` y marca las que «se dan de alta en el plan al
> contabilizar»; una subcuenta escrita a mano dice de qué cuenta cuelga.

## Bloqueos y avisos de tercero (Inc TER1, completado en T6b)

Equivale al `AcreedorBloqueos` de Hispatec: permite **parar o advertir** las operaciones con un tercero
en un proceso concreto, con **motivo obligatorio**, **vigencia** opcional y **autoría**. Es un control más
fino que el límite de riesgo: no mira importes. `BloqueoTercero` es **por empresa** y apunta al
`SujetoId` (la identidad compartida por los roles de cliente y proveedor): un bloqueo de ventas afecta al
cliente y uno de compras al proveedor del mismo sujeto.

### Qué se guarda

- `Nivel`:
  - `Bloqueo` impide la operación (409 con el motivo);
  - `Aviso` la deja hacer y devuelve el motivo para que quien opera lo lea.
- `Proceso`: un grupo o una operación concreta.

  | Proceso | Cubre |
  |---|---|
  | `Ventas` | presupuestos, pedidos, albaranes y facturas/tickets de venta (no los cobros) |
  | `Compras` | pedidos de compra, recepciones y facturas de compra/gastos (no los pagos) |
  | `Todo` | todo lo anterior, cobros y pagos incluidos |
  | `Presupuestos`, `PedidosVenta`, `AlbaranesVenta`, `FacturasVenta` | solo esa operación de venta |
  | `Cobros` | domiciliación de sus recibos en remesas SEPA |
  | `PedidosCompra`, `RecepcionesCompra`, `FacturasCompra` | solo esa operación de compra |
  | `Pagos` | pagos manuales, transferencias SEPA y confirming |

- `Motivo` (obligatorio, hasta 400 caracteres) y `FechaInicio` / `FechaFin` (sin fechas: desde hoy y
  hasta que se levante).
- `CreadoPor` / `CreadoEn`, y al levantarlo `LevantadoPor` / `LevantadoEn`. No se borra: queda en el
  histórico.
- Errores de dominio: `bloqueo.motivo_requerido`, `bloqueo.fechas`, `bloqueo.proceso_invalido`,
  `bloqueo.nivel_invalido`, `bloqueo.levantado` (cambiar uno levantado), `bloqueo.ya_levantado`.

### Dónde se aplica

`ControlBloqueosTercero` (Terceros/Aplicación) lo comprueban los casos de uso antes de crear nada:

| Operación | Proceso que mira |
|---|---|
| Crear o cambiar un presupuesto | `Presupuestos` |
| Crear un pedido de venta (también desde presupuesto) | `PedidosVenta` |
| Entregar un pedido (albarán) | `AlbaranesVenta` |
| Emitir una factura (desde pedido, presupuesto, proyecto o recurrente) o un ticket con cliente | `FacturasVenta` |
| Crear una factura recurrente | `FacturasVenta` |
| Remesa SEPA y lista de vencimientos domiciliables | `Cobros` |
| Crear un pedido de compra | `PedidosCompra` |
| Recibir mercancía de un pedido | `RecepcionesCompra` |
| Registrar o cambiar de proveedor un gasto / factura de compra | `FacturasCompra` |
| Pago manual, transferencias SEPA y confirming | `Pagos` |

- Un **bloqueo** responde 409 `cliente.bloqueado` o `proveedor.bloqueado` con el texto
  «El cliente X está bloqueado para facturas de venta: motivo.».
- Un **aviso** deja hacer la operación y añade su texto a la respuesta en la cabecera `X-Avisos`. La
  cabecera lleva un JSON con un array de textos, codificado para URL, y solo va en respuestas 2xx. La
  ponen `IAvisosPeticion` (por petición) y `MiddlewareAvisos`.
- En procesos por lotes el bloqueado se omite y se dice por qué, sin parar el resto:
  - la emisión de recurrentes devuelve `Omitidas`;
  - la remesa y las transferencias no incluyen sus recibos o pagos y explican el motivo.
- Si el pago al contado de un gasto está bloqueado por `Pagos`, el gasto se registra, el pago no, y se
  explica en el aviso de riesgo.

### API

- `GET /sujetos/{id}/bloqueos` — activos e histórico del tercero en la empresa activa (`cliente.leer`).
- `GET /sujetos/bloqueos/vigentes` — los vigentes hoy de toda la empresa, para marcar las listas
  (`cliente.leer`).
- `POST /sujetos/{id}/bloqueos` — `{ proceso, nivel, motivo, fechaInicio, fechaFin }` (`tercero.bloquear`).
- `PUT /sujetos/bloqueos/{bid}` — cambia proceso, nivel, motivo o vigencia de uno activo (`tercero.bloquear`).
- `DELETE /sujetos/bloqueos/{bid}` — lo levanta y guarda quién y cuándo (`tercero.bloquear`).

El permiso nuevo `tercero.bloquear` («Bloquear clientes y proveedores») lo tienen Propietario y Usuario;
Solo lectura no. Los roles personalizados lo añaden en Roles.

### Pantallas

- **Ficha React de cliente y de proveedor:**
  - pestaña **Bloqueos** (no aparece en un alta). Muestra los activos con tipo, a qué afecta, motivo,
    vigencia, estado (vigente, programado, caducado) y quién lo puso, y debajo el histórico con quién lo
    levantó;
  - con `tercero.bloquear` se puede bloquear, poner un aviso, cambiar y levantar (con confirmación).
    Estas acciones se aplican al momento, sin pulsar «Guardar» en la ficha;
  - el desplegable «Afecta a» ofrece lo del lado de la ficha y «Todo»;
  - la cabecera lleva la marca «Bloqueado» (roja) o «Con aviso» (ámbar), con los motivos en el tooltip.
- **Listas React:**
  - la de clientes marca a quien tiene un bloqueo o aviso vigente de ventas en la columna Estado; la de
    proveedores lo hace junto al nombre, con los de compras;
  - el filtro «Con bloqueo N» aparece cuando hay alguno.
- **Interfaz clásica:**
  - las mismas marcas en sus listas de clientes y proveedores;
  - los avisos de `X-Avisos` se muestran como avisos que no se cierran solos.
- **Avisos en React:** `escucharAvisos` del cliente API los recoge y `ProveedorToast` los muestra con
  borde ámbar y botón de cerrar, una sola vez aunque se repitan.

### Persistencia

Esquema `terceros`, tabla `bloqueo_tercero` (filtro multiempresa). Migraciones:

- `BloqueoTercero`;
- `NivelYProcesosBloqueo`:
  - `proceso` pasa a 30 caracteres;
  - añade `nivel` (por defecto `Bloqueo`), `creado_por`, `levantado_en` y `levantado_por`;
  - rellena `levantado_en` de los ya levantados con su fecha de modificación.

### Tests

- Unitarios Terceros:
  - `BloqueoTerceroTests`: qué cubre cada proceso, nivel, autoría, validaciones, cambiar y levantar;
  - `ControlBloqueosTerceroTests` (8): bloqueo frente a aviso, mensajes y vetados por lote.
- Integración `BloqueoTerceroTests` (13): todos los procesos de venta, compra, cobro y pago; el aviso en
  `X-Avisos`; histórico, cambio y levantamiento; validaciones y permisos.
- React:
  - `bloqueos-terceros.test.tsx` (12);
  - `api.test.ts` (+2);
  - `fichas-terceros.test.tsx` (pestañas).
- Clásica `bloqueosTerceros.test.ts` (5).

## Contacto del tercero: teléfonos, emails, personas y direcciones (T2, en el sujeto)

Todo lo que sirve para localizar a un tercero cuelga de su `Sujeto` (decisión D4). Por eso un cliente y
un proveedor con el mismo NIF ven y editan **el mismo** contacto. Cada ficha conserva solo dos datos
propios: su email (de facturación en el cliente) y su domicilio.

| Dato | Dónde vive | Reglas |
|---|---|---|
| Teléfono, móvil, fax, web | columnas del `Sujeto` | teléfono: 6 a 15 cifras, `+` solo al principio, extensión opcional (`ext. 12`); web: http/https con dominio (se le añade `https://` si falta) |
| Emails por documento | `EmailSujeto` (1:N) | email válido (`nombre@dominio.tld`, dominio en minúsculas, máx. 254); **uso** General · Facturas · Presupuestos · Pedidos · Albaranes · Pagos; «a quién corresponde»; sin repetir email+uso |
| Personas de contacto | `ContactoSujeto` (1:N) | nombre obligatorio; cargo, **departamento**, teléfono, móvil, email (validados), **notas**; una sola **principal** |
| Direcciones | `DireccionSujeto` (1:N) | uso Envío · Facturación · Fiscal · Otra; calle, CP, población, provincia, país; **persona que recibe**, **teléfono** y **horario/instrucciones de entrega**; una **predeterminada** por uso; no puede estar vacía |
| Cuentas bancarias | `CuentaBancariaSujeto` (1:N) | completadas en T4a (ver «Cuentas bancarias del tercero») |
| Email y domicilio de la ficha | `Cliente`/`Proveedor`/`Agricultor` | se validan **al darlos de alta o cambiarlos**; una ficha antigua con datos mal se puede seguir editando |
| Comunicaciones comerciales | columnas del `Sujeto` (T7e3b) | `Acepta` · `Rechaza` · `SinIndicar` (por defecto), **desde** qué fecha (no futura) y **cómo consta** (máx. 200); ver «Etiquetas de correspondencia y mailing» |

**Código postal español.** Son 5 cifras y las dos primeras (01–52) son la provincia del INE. Al guardar
una dirección o una ficha de España, el CP se compacta y, si la provincia está vacía, se rellena con su
nombre oficial (p. ej. «Valencia/València»). Un CP que no existe se rechaza (`direccion.cp_invalido`).
La ficha React hace lo mismo al escribirlo.

Las reglas están en `Nucleo.Comun` (`CorreoElectronico`, `Telefono`, `PaginaWeb`, `CodigosPostales`,
`Direccion.Completar`) para que cualquier módulo las use igual.

### Guardar el contacto de una vez

`PUT /sujetos/{id}/contactabilidad` recibe el bloque entero: teléfonos y web, y las listas `emails`,
`contactos` y `direcciones`. Cada lista es su **estado final**:

- un elemento con `id` que ya existe se modifica;
- uno sin `id` se crea;
- los que faltan se borran;
- una lista `null` se deja como está.

Se valida todo antes de tocar nada. Si algo falla, no se guarda nada y la respuesta dice qué está mal
(«Persona de contacto «Ana»: el email «ana@» no es válido…», «Dirección «Almacén»: el código postal…»).
También se rechaza que haya dos principales, dos predeterminadas del mismo uso o un email repetido
con el mismo uso. `GET` devuelve el mismo bloque y además las fichas (roles) del sujeto.

### A quién se envían los documentos

`IDestinatariosCorreo` (puerto del núcleo, implementado en Terceros) propone los emails de un cliente
o de un proveedor para un tipo de documento. Primero van los recomendados:

1. **Facturas:** el email de facturación de la ficha y los emails con uso Facturas. Si no hay, los de
   uso General. Si tampoco, el de la persona de contacto principal.
2. **Presupuestos, pedidos, albaranes y pagos:** los emails con ese uso. Si no hay, los de uso General
   y el de la ficha. Si tampoco, el de la persona principal.

Después van los demás emails, sin repetir. `POST /…/enviar` (factura, presupuesto, pedido y albarán de
venta) ya no necesita el email:

- **sin email:** se envía a los recomendados, todos en el mismo correo;
- **con email:** se envía a lo escrito, uno o varios separados por comas, después de validarlos;
- **sin ninguno de los dos:** 400 `correo.destinatario`, que explica dónde añadirlo.

La pantalla clásica propone los recomendados al pedir el email.

### API

- `GET/PUT /sujetos/{id}/contactabilidad`: bloque completo.
- `GET/POST /sujetos/{id}/emails` y `PUT/DELETE /sujetos/emails/{eid}`: emails por documento (409
  `contacto.email_repetido`).
- `GET/POST /sujetos/{id}/direcciones` y `PUT/DELETE /sujetos/direcciones/{did}`: al marcar una como
  predeterminada se desmarca la otra del mismo uso.
- `GET/POST /sujetos/{id}/contactos` y `PUT/DELETE /sujetos/contactos/{cid}`: al marcar uno como
  principal se desmarca el otro.
- `GET/POST /sujetos/{id}/cuentas-bancarias` y `PUT/DELETE /sujetos/cuentas-bancarias/{bid}`.
- `GET /clientes/{id}/destinatarios?uso=Facturas` y `GET /proveedores/{id}/destinatarios?uso=Pagos`.
- `GET /facturas|presupuestos|pedidos-venta|albaranes-venta/{id}/destinatarios`.

Cada destinatario lleva `email`, `nombre`, `origen` (p. ej. «Email de facturas», «Persona de contacto
principal») y `recomendado`.

### Ficha React

Las fichas de cliente y proveedor tienen estas pestañas: Datos (con el domicilio), **Contacto**
(teléfonos, web, email de la ficha y emails por documento), **Personas** y **Direcciones** (lista y
editor debajo), luego Comercial o Compra y pago, Fiscal y Bancos.

- **Cuándo se guarda el contacto:** al pulsar Guardar se guarda primero la ficha y después el contacto
  en su sujeto. Solo se envía si se ha tocado.
- **Alta con un NIF que ya existe:** la ficha carga el contacto que ya tiene ese sujeto. Lo nuevo se
  añade y no se borra nada de lo que tenía.
- **Aviso de contacto común:** si el NIF tiene otras fichas, un aviso lo dice en las tres pestañas.
- **Errores:** llevan a su pestaña. Si la ficha se ha guardado pero el contacto no, la ficha queda
  abierta para corregirlo.

### Persistencia

Esquema `terceros`:

- `sujeto` gana `telefono`, `movil`, `fax` y `web`;
- `direccion_sujeto` gana `contacto`, `telefono` y `observaciones`;
- `contacto_sujeto` gana `departamento` y `notas`, y su email se amplía a 254;
- tabla nueva `email_sujeto` (uso como texto, índice por sujeto).

Todas se aíslan con el filtro de grupo. Migración `ContactoSujetoCompleto`.

### Tests

- **Unitarios:**
  - `MediosContactoTests`: email, teléfono, web, CP y provincia, `Direccion.Completar`.
  - `ContactabilidadSujetoTests` y `ContactoTerceroTests`: dirección, persona y email; medios del sujeto;
    email y CP de la ficha; orden de destinatarios.
- **Integración** (`ContactoTerceroEndpointsTests`):
  - bloque completo compartido por cliente y proveedor del mismo NIF;
  - semántica de reemplazo y validación de todo o nada (7 casos);
  - CRUD de emails con 409, principal y predeterminada;
  - email y CP de la ficha con provincia automática;
  - destinatarios de cliente y proveedor;
  - envío de un pedido sin email (a los recomendados) y con varios emails escritos.
- **React:**
  - `fichas-terceros.test.tsx`: pestañas; carga, edición y envío del bloque; sin cambios no se envía;
    persona sin nombre; error del servidor en Personas; alta con NIF existente; CP → provincia;
    proveedor.
  - `ContactoSujeto.test.ts`: cuerpo, fusión, revisión y provincias.

## Condiciones de venta, notas y cliente potencial (T3a)

La ficha de cliente guarda cómo se le vende por defecto. Los pedidos y las facturas lo toman cuando no
indican otra cosa.

| Dato | Campo | Reglas |
|---|---|---|
| Descuento por pronto pago | `DescuentoProntoPago` | de 0 a 100 %, con 2 decimales (`cliente.pronto_pago_invalido`) |
| Portes | `Portes` | `NoAplica` (no se indican) · `Pagados` (los paga la empresa) · `Debidos` (los paga el cliente) |
| Incoterm | `Incoterm` | Incoterm 2020: EXW, FCA, CPT, CIP, DAP, DPU, DDP, FAS, FOB, CFR, CIF; se guarda en mayúsculas; vacío = ninguno (`cliente.incoterm_invalido`) |
| Moneda | `Divisa` | en la que se le hacen los presupuestos, pedidos, albaranes y facturas; vacía = euros (`cliente.divisa`). Ver «En la moneda del cliente» en `ventas.md` |
| Idioma de sus documentos | `Idioma` | en el que recibe los presupuestos, pedidos, albaranes, facturas y sus correos: inglés, francés, alemán, italiano o portugués; vacío = español (`idioma.desconocido`). Ver `idiomas-documentos.md` |
| Cada cuánto se le factura | `PeriodicidadFactura` | `Mensual` · `Quincenal` · `Semanal` · `Diaria`; lo usa **Facturar en bloque** (ver `ventas.md`) |
| Qué albaranes van en la misma factura | `AgrupacionFactura` | `TodoJunto` · `PorDireccion` · `PorPedido` · `PorReferencia` · `PorAlbaran` |
| Sus pedidos, en albaranes | `AgrupacionAlbaran` | `Indiferente` (le da igual) · `UnoPorPedido` · `Juntos` (`cliente.agrupacion_albaran`); lo usan **Entregar en bloque** y el albarán a mano |
| Observaciones para documentos | `ObservacionesDocumentos` | hasta 1000 caracteres; se proponen en sus pedidos y facturas, y salen impresas |
| Observaciones internas | `Observaciones` | hasta 2000 caracteres; no salen en ningún documento |
| Cliente potencial | `EsPotencial` | se le hacen presupuestos, pero no pedidos, facturas, tickets ni facturas recurrentes |

La lista de Incoterms está en un solo sitio, `Nucleo.Comun.Incoterms`. La usan la ficha, la factura,
el pedido y el albarán de venta, y el pedido y el albarán de compra. `CondicionPortes` también está en
el núcleo y tiene los mismos valores que los portes de los documentos de venta.

### Qué toman los documentos

| Documento | Lo que se deja vacío se toma de la ficha |
|---|---|
| Factura (`POST /facturas`) | Incoterm, portes, pronto pago, observaciones; y, como ya hacía, comercial, transportista, forma de pago, IRPF y recargo |
| Pedido (`POST /pedidos-venta`) | comercial y transportista (con su nombre), Incoterm, portes, observaciones |
| Pedido desde presupuesto | toda esa cabecera, porque el presupuesto no la lleva |
| Factura de un pedido | hereda la cabecera del pedido tal cual; el pronto pago, que es una condición de pago, lo pone la ficha |

Para dejar un documento **sin** Incoterm o **sin** observaciones aunque la ficha los tenga, se envía
una cadena vacía (`""`). `null`, o no enviar el campo, significa «lo de la ficha». Con los portes y el
pronto pago basta con enviar el valor (`NoAplica`, `0`).

**Cliente potencial.** Pedido, factura, ticket y alta de factura recurrente responden 409
`cliente.potencial`, con un mensaje que nombra al cliente y dice cómo resolverlo. Al quitar la marca en
la ficha ya se le puede vender, incluso convertir el presupuesto que se le hizo. Las recurrentes que ya
existían no se emiten mientras el cliente sea potencial.

### Pantallas

- **Ficha React:**
  - casilla «Cliente potencial» en Datos;
  - pronto pago, portes e Incoterm en Comercial;
  - pestaña **Notas** con las dos observaciones;
  - la lista y la cabecera de la ficha marcan «Potencial»;
  - los errores del servidor llevan a su pestaña.
- **Pedido y factura React:** el cliente potencial sale en el desplegable, pero no se puede elegir.
- **Factura clásica:** al elegir cliente propone su Incoterm, portes, pronto pago y observaciones, y
  avisa si es potencial. Las observaciones solo se sustituyen si estaban vacías o eran las propuestas.
  Se envía lo que queda en el formulario, también lo que se ha vaciado a propósito.
- **Importación CSV** (`POST /clientes/importar`): admite las columnas `potencial` (sí/no), `incoterm`,
  `portes` (pagados/debidos), `pronto pago`, `observaciones`, `observaciones documentos`, `periodicidad factura` (mensual,
  quincenal, semanal, diaria), `agrupación factura` (todo, dirección, pedido, referencia, albarán), `albaranes por pedido` (sí, no o juntos), `albaranes con precios` y `se factura a` (el código o el NIF de quien paga, que puede venir en el mismo fichero; `0012`, `C-12` y `12` son el mismo código). Un Incoterm
  erróneo marca la fila con su error, también al previsualizar.

### Persistencia y tests

- **Persistencia:** la tabla `terceros.cliente` gana `es_potencial`, `observaciones`,
  `observaciones_documentos`, `descuento_pronto_pago` numeric(5,2), `portes` (texto, `NoAplica` en los
  clientes que ya existían) e `incoterm`. Migración `ClienteCondicionesVenta`.
- **Unitarios:** `ClienteCondicionesVentaTests` (rango, normalización, Incoterm 2020, longitudes, no
  cambia nada si algo falla).
- **Integración:** `ClienteCondicionesVentaTests`:
  - ida y vuelta de la ficha y PUT parcial que las conserva o las quita;
  - 400 con el código del error;
  - factura y pedido sin condiciones (toman las de la ficha) y con las suyas (mandan);
  - factura del pedido;
  - pedido desde presupuesto;
  - el cliente potencial vetado en los cinco caminos de venta;
  - importación CSV.
- **React:**
  - `fichas-terceros.test.tsx`: pestañas, carga y envío, validación local, salto de pestaña y potencial;
  - `ventas.test.tsx`: potencial deshabilitado en el pedido;
  - `clasica/condicionesVentaCliente.test.ts`: propuesta y envío en la factura clásica.

## Régimen de IVA, modelo 347 y códigos DIR3 (T3b)

La pestaña **Fiscal** de la ficha de cliente reúne cómo tributan sus ventas.

| Dato | Campo | Reglas |
|---|---|---|
| Régimen de IVA | `RegimenIva` | `General` · `Intracomunitario` · `Exportacion` · `Exento` · `InversionSujetoPasivo` (`cliente.regimen_iva_invalido`) |
| Excluir del modelo 347 | `ExcluirModelo347` | sus facturas no entran en el 347 |
| Administración pública | `EsAdministracionPublica` + tres `Dir3…` | los tres códigos son obligatorios y tienen formato DIR3 |
| Retención IRPF y recargo de equivalencia | ya existían | sin cambios |

**Coherencia del régimen** (se comprueba con el domicilio y el NIF-IVA ya puestos):

- **Intracomunitario** (art. 25 LIVA): pide NIF-IVA y un país de la UE distinto de España. El país es
  el del domicilio o, en fichas antiguas sin país, el prefijo del NIF-IVA (`cliente.regimen_intracomunitario`).
- **Exportación** (art. 21 LIVA): cliente de fuera de la UE, o de Canarias, Ceuta o Melilla (código
  postal 35, 38, 51 o 52) (`cliente.regimen_exportacion`).
- **Exento** (art. 20) e **inversión del sujeto pasivo** (art. 84): no dependen del domicilio.

**DIR3.** Una Administración pública necesita los tres códigos (oficina contable, órgano gestor, unidad
tramitadora): `cliente.dir3_incompleto`. Cada uno tiene 9 caracteres, una letra y ocho letras o
cifras, y se guarda en mayúsculas: `cliente.dir3_invalido`, con el rol y el código en el mensaje. Se
comprueba al marcarla como AAPP o al cambiar un código. Una ficha antigua con los códigos incompletos se
puede seguir editando (email, condiciones…) mientras no se toquen. Al desmarcar AAPP se borran.

### Qué hace el régimen en las ventas

Con un régimen distinto del general, las líneas **que llevarían cuota** de sus documentos pasan al tipo
de IVA de la empresa de esa clase de IVA; las que ya iban exentas o no sujetas se quedan como están.

| Régimen | Clase de IVA | Tipo estándar |
|---|---|---|
| Intracomunitario | `Intracomunitario` | `INTRA` |
| Exportación | `Exportacion` | `EXPORT` |
| Exento | `Exento` | `IVA0` |
| Inversión del sujeto pasivo | `InversionSujetoPasivo` | `ISP` |

- Se usa el tipo estándar si está activo; si no, el primer tipo activo de la clase por código
  (`Catalogo.IIvaPorClase`). Si la empresa no tiene ninguno activo, el documento no se crea: 400
  `venta.regimen_iva_sin_tipo`, con el cliente y dónde arreglarlo.
- Se aplica en la **factura** (también los cargos y el abono por pronto pago, y por tanto en las
  facturas de pedidos, presupuestos y recurrentes), en el **pedido** (líneas y cargos) y en el
  **presupuesto**. La factura lleva la mención legal del tipo (art. 25, 21, 20 u 84).
- Ninguno de esos tipos lleva cuota, así que tampoco recargo de equivalencia, aunque la ficha lo tenga.
- La rectificativa no lo aplica: corrige la factura original con el IVA de sus líneas. El ticket
  tampoco: es una factura simplificada a consumidor final.
- La plantilla de una factura recurrente guarda el IVA de cada línea. El régimen se aplica al emitir,
  así que si el cliente cambia de régimen manda el vigente.

**Modelo 347.** Las facturas de un cliente con `ExcluirModelo347` quedan fuera del 347 y el resumen las
cuenta en `DocumentosExcluidosFicha` (ver `modelo-347.md`).

### Pantallas

- **Ficha React, pestaña Fiscal:** selector «Régimen de IVA», casilla «Excluir del modelo 347» y los
  DIR3 limitados a 9 caracteres. Los errores de régimen, DIR3 y 347 llevan a esta pestaña.
- **Factura, pedido, presupuesto y factura recurrente React:** con un cliente de régimen especial, el
  IVA de las líneas sujetas aparece fijado al del régimen (`INTRA`, `EXPORT`…), los totales ya van sin
  cuota y un aviso dice qué régimen se aplica. Factura, pedido y presupuesto envían ese código.
- **Factura clásica:** la cabecera avisa del régimen («IVA según su régimen: exportación exenta») y los
  totales y el desglose ya van sin cuota ni recargo.
- **Importación CSV:** columnas `régimen IVA` (general, intracomunitario/UE, exportación, exento,
  ISP/inversión; un valor desconocido marca la fila con su error) y `excluir 347` (sí/no).

### Persistencia y tests

- **Persistencia:** `terceros.cliente` gana `regimen_iva` (texto, `General` en los clientes que ya
  existían) y `excluir_modelo_347`. Migración `ClienteFiscal`.
- **Unitarios:**
  - `ClienteFiscalTests` (Terceros): coherencia de cada régimen, formato DIR3, normalización, ficha
    antigua;
  - `RegimenIvaVentaTests` (Facturación): clase por régimen, falta de tipo, líneas con y sin cuota,
    código del pedido;
  - `Modelo347CalculoTests` (Informes): exclusión por ficha.
- **Integración** (`ClienteFiscalTests`):
  - ida y vuelta y PUT parcial;
  - 400 con su código (régimen y DIR3);
  - factura intracomunitaria con cargos, pronto pago y una línea no sujeta;
  - cada régimen con su tipo, sin cuota ni recargo, y su mención;
  - pedido y su factura; presupuesto (régimen y catálogo de la empresa);
  - empresa sin tipo activo;
  - 347;
  - DIR3 de una ficha antigua;
  - importación CSV.
- **React:** `fichas-terceros.test.tsx` (pestaña Fiscal), `ventas.test.tsx` (editor y pedido),
  `Facturas.test.tsx` (exportación), `informes.test.tsx` (aviso del 347) y
  `clasica/regimenIvaCliente.test.ts`.

## Riesgo del cliente: límite con historial, avales y control al vender (T3c)

El detalle está en `riesgo.md`. En la ficha:

- El **límite de riesgo** sale de la pestaña Comercial y pasa a la pestaña **Riesgo**. Cada cambio pide
  un motivo y queda en el historial con fecha, antes, después y usuario. Cambiarlo pide el permiso
  `riesgo.gestionar` (también desde la ficha, el alta o la importación CSV).
- Pestaña **Avales**: entidad, importe, referencia, vigencia y notas de cada aval, y el historial del
  límite.
- La pestaña Riesgo enseña el riesgo calculado: vencido, por vencer, abonos, cartera inicial, servido
  sin facturar y pedido sin servir (estos dos suman según la empresa), disponible, % consumido, la
  parte sin cubrir por avales y los documentos pendientes.
- La lista de clientes muestra el riesgo frente al límite y marca a quien está cerca o lo supera.

**Persistencia:** `terceros.cliente_limite_riesgo` y `terceros.cliente_aval` (migración
`ClienteCreditoRiesgo`, que crea el historial de los límites que ya existían).

**Tests:** `CreditoClienteTests` (unitarios), `RiesgoClienteEndpointsTests` (integración) y
`riesgo-cliente.test.tsx` (React).

## Ficha de situación de cliente y proveedor (T7e2a)

Todo lo abierto con un tercero en la **empresa activa**, a la fecha de hoy, en una pestaña **Situación** de su
ficha (React y clásica, que embebe la React) y en un **impreso PDF** de una página. Solo lectura: se calcula al
abrir la pestaña.

**Cliente** (`GET /clientes/{id}/situacion`, permiso `cliente.leer`):

- Cabecera: código, NIF, razón social, nombre comercial, domicilio en una línea («Calle, CP Población
  (Provincia)», sin repetir la provincia si coincide con la población y con el país si no es España), teléfono y
  móvil, email, forma de cobro (la de las condiciones de la empresa o, si no hay, la de la ficha), comercial, zona,
  tipo, estado (alta/baja) y límite de riesgo.
- Avisos: baja, riesgo superado y cada bloqueo o aviso vigente de ventas («Bloqueado en ventas hasta el
  31/01/2027: motivo»).
- Cifras: riesgo (con el % del límite y su estado), disponible, vencido, por vencer, servido sin facturar y pedido
  sin servir (diciendo si suman al riesgo según la empresa), ventas del ejercicio con la variación frente al año
  anterior a la misma fecha y presupuestos vigentes.
- Tablas: facturas pendientes de cobro (con los días vencidos), pedidos abiertos, presupuestos abiertos (los
  caducados marcados, fuera del total), **albaranes pendientes de facturar** y las últimas facturas emitidas. El
  impreso añade la cartera inicial pendiente y los avales vigentes cuando los hay.

**Proveedor o acreedor** (`GET /proveedores/{id}/situacion`, permiso `compra.leer`):

- La misma cabecera (forma de pago; tipo «Acreedor · Suministros» en los acreedores; sin comercial ni zona).
- Avisos: baja, límite superado y bloqueos o avisos vigentes de compras o pagos.
- Cifras: **pendiente de pago** frente a `LimiteRiesgo` (la misma regla que avisa al registrar un gasto),
  disponible, vencido, por vencer (en plazos), recibido sin facturar, pendiente de recibir, pendiente de facturar
  (sin IVA, de los pedidos abiertos) y compras del ejercicio.
- Tablas: vencimientos pendientes de pago (plazo «1/3» o «Único», días vencidos), pedidos de compra abiertos
  (confirmados, en curso o pendientes de aprobación), albaranes pendientes de facturar y últimas facturas
  recibidas.

**Albaranes pendientes de facturar.** Se factura por pedido, no por albarán: lo que falta por facturar de cada
línea (lo servido o recibido menos lo facturado, sin pasar de lo pendiente de facturar) se atribuye a sus
albaranes **más recientes** primero (`RepartoPendienteAlbaranes`, en el Núcleo). Así un albarán ya facturado no
reaparece y la suma coincide con el «servido sin facturar» del riesgo. En ventas se valora al precio con
descuento de la línea, con los cargos porcentuales y con IVA; en compras, a precio de la línea sin IVA (el pedido
de compra no lleva IVA hasta su factura).

**Impreso.** `GET /clientes/{id}/situacion/pdf` y `GET /proveedores/{id}/situacion/pdf` (mismos permisos) con el
botón **Imprimir situación** de la pestaña. Archivo `situacion-{cliente|proveedor|acreedor}-{código-nombre}-{aaaammdd}.pdf`.
Lo compone `ImpresoSituacionTerceros` sobre la plantilla genérica de fichas `GenerarPdfFicha` (Documentos):
emisor, datos en rejilla, avisos coloreados, cifras en recuadros y secciones en tablas con totales y nota.

**Tests:** unitarios `PendienteAlbaranesVentaTests` (6), `PendienteCompraPedidoTests` (5) e
`ImpresoSituacionTercerosTests` (8); integración `SituacionTercerosEndpointsTests` (5); React
`situacion-tercero.test.tsx` (8).

## Listado y detalle de terceros (T7e3a)

El listado de clientes, proveedores o acreedores de la **empresa activa** con sus datos de identificación y
contacto, para revisarlos, imprimirlos o llevarlos a una hoja de cálculo; y el **detalle de datos**, que imprime la
ficha completa de cada uno de los que salen en el listado.

**Qué se lista** (`GET /informes/terceros`, permiso `informe.leer` y, además, `cliente.leer` para los clientes o
`compra.leer` para proveedores y acreedores; si falta, 403 `informe.terceros_sin_permiso`). La clase es
`Clientes` (por defecto), `Proveedores`, `Acreedores` o `ProveedoresYAcreedores`. Cada línea lleva:

- Código, nombre, nombre comercial y NIF.
- Domicilio de la ficha en una línea («Calle, CP Población (Provincia)»; la provincia no se repite si es la
  población, tampoco cuando está escrita en otra lengua: «46004 Valencia», no «46004 Valencia (Valencia/València)»).
- Teléfono y móvil del sujeto, web, y el **email al que se le escribe**: el primero de uso General; si no hay, el de
  la ficha; si no, el primero de cualquier otro uso y, por último, el de la persona de contacto principal.
- **Persona de contacto**: la principal (o la primera), como «Nombre (Cargo)».
- Comercial, zona y tipo (los acreedores, «Acreedor · tipo de acreedor · tipo»), forma de pago (la de las
  condiciones de la empresa manda sobre la de la ficha), alta y baja, potencial, y el **bloqueo o aviso** vigente
  de su lado (ventas para clientes; compras o pagos para proveedores), con el bloqueo por delante del aviso.

Se respeta la visibilidad por actividades del usuario (área Ventas o Compras), como en las listas.

**Filtros.** Texto (código, nombre, nombre comercial, NIF, población o email), comercial y zona (id o `sin`; solo
clientes), tipo (nombre o `sin`), provincia (en cualquiera de sus lenguas: «Valencia» encuentra «Valencia/València»),
país, código postal desde/hasta, fecha de alta desde/hasta, estado (`Alta` por defecto, `Baja`, `Todos`),
potenciales (`Incluir`, `Solo`, `Excluir`; solo clientes), tipo de acreedor (solo con acreedores), solo con
bloqueo o aviso y con o sin email. Lo que no se aplica a la clase se rechaza (`informe.filtro_solo_clientes`,
`informe.filtro_solo_acreedores`) y los rangos al revés también (`informe.rango_invalido`).

**Agrupación y orden.** Sin agrupar, por comercial o zona (clientes), tipo, provincia (por su nombre oficial: los
escritos en una u otra lengua van juntos) o país (España primero); los «sin asignar» al final. Orden por nombre,
código (numérico si lo es), código postal o población (los que no tienen, al final). La respuesta trae el resumen:
total, con email, con teléfono, con bloqueo, de baja y potenciales.

**Impresos y exportación** (mismos filtros):

- `GET /informes/terceros/pdf`: el listado en A4 apaisado con la plantilla de la empresa, los filtros y el orden
  en el subtítulo y una fila de cabecera por grupo. Archivo `listado-{clientes|proveedores|…}-aaaammdd.pdf`.
- `GET /informes/terceros/detalle/pdf`: el **detalle de datos**, la ficha completa de cada tercero seguida (o una
  por hoja con `unaPorPagina=true`). Cliente: comercial, zona, forma de cobro y días de pago, tarifa,
  transportista, portes, incoterm, pronto pago, límite de riesgo, régimen de IVA, recargo, IRPF, 347, IBAN de cobro
  y mandato SEPA. Proveedor o acreedor: forma y días de pago, plazo de entrega, pedido mínimo, transportista,
  portes, incoterm, pronto pago, límite, régimen e IVA por defecto, criterio de caja, retención con su clave, 347
  e IBAN de pago. Con los avisos (baja, potencial, bloqueos), las personas de contacto, los emails por uso, las
  direcciones y las observaciones. Hasta 2.000 fichas (`informe.demasiadas_fichas`). Archivo
  `detalle-{clase}-aaaammdd.pdf`.
- `GET /informes/terceros/csv` (permiso `datos.exportar`): todas las columnas, con BOM para Excel y listo para una
  combinación de correspondencia; con «Grupo» delante si se agrupa.

**Pantallas.** React: **Listado de terceros** (`/listado-terceros`), en Ventas → Análisis («Listado de clientes»),
Compras → Análisis («Listado de proveedores», `?clase=Proveedores`) e Informes → Terceros. Clase en un selector
segmentado, búsqueda, rejilla de filtros que cambia con la clase, cifras, tabla agrupada; el nombre abre la ficha
(cliente, proveedor o acreedor); botones **Imprimir detalle** (con «Una ficha por hoja»), **Exportar CSV** e
**Imprimir**. Clásica: panel **Listado de terceros** en Análisis de gestión → Terceros.

**Datos de demostración.** `datos-demo.py/.ps1` dan a los cinco clientes y a los proveedores domicilio completo,
teléfonos, web, emails por uso y personas de contacto, para que el listado y el detalle salgan con contenido.

**Tests:** unitarios `ListadoTercerosTests` (17); integración `ListadoTercerosEndpointsTests` (20); React
`listado-terceros.test.tsx` (13).

## Etiquetas de correspondencia y mailing (T7e3b)

Desde el listado de terceros, con sus mismos filtros: **etiquetas** para los sobres, impresas en hojas A4 de
etiquetas adhesivas, y la lista de **destinatarios de un mailing** que respeta si cada uno acepta publicidad por
email.

### Consentimiento de comunicaciones comerciales (art. 21 LSSI)

Cada sujeto guarda si **acepta** que se le envíe publicidad por email (`Comunicaciones`: `SinIndicar`, `Acepta`,
`Rechaza`), **desde** qué fecha (`FechaComunicaciones`) y **cómo consta** (`OrigenComunicaciones`: «Formulario de la
web», «Cláusula del contrato»…). Al estar en el sujeto, el cliente y el proveedor con el mismo NIF comparten la
decisión. `Sujeto.RegistrarComunicaciones` lo valida: la fecha no puede ser futura
(`sujeto.comunicaciones_fecha_futura`) y el origen tiene como mucho 200 caracteres
(`sujeto.comunicaciones_origen_largo`); al cambiar de decisión sin fecha se toma la de hoy, si la decisión no
cambia se conserva la que había, y volver a «sin indicar» borra fecha y origen.

Viaja en el bloque de contacto: `PUT /sujetos/{id}/contactabilidad` acepta `comunicaciones` (`{estado, fecha,
origen}`; `null` lo deja como está) y `GET` lo devuelve. La ficha React lo muestra en la pestaña **Contacto**,
sección «Comunicaciones comerciales»: «Publicidad por email» (Sin indicar · Acepta · No acepta), «Desde» y «Cómo
consta». El listado de terceros lo trae en cada línea, lo filtra (`comunicaciones`: `Acepta`, `SinIndicar`,
`Rechaza`, `NoRechaza`), lo marca («Sin publicidad») y lo exporta en el CSV («Comunicaciones comerciales», «Fecha
comunicaciones»); el detalle de datos lo imprime en cada ficha.

### Etiquetas

`GET /informes/terceros/etiquetas` (vista previa en JSON) y `/etiquetas/pdf` (el PDF), con los filtros del listado
y estas opciones:

| Opción | Valores |
|---|---|
| `formato` | hoja A4 de etiquetas: `70x37` (3×8, por defecto), `70x42` (3×7), `63x38` (3×7), `105x37` (2×8), `99x38` (2×7) y `99x67` (2×4); la lista con medidas y márgenes, en `/etiquetas/formatos` |
| `direccion` | `fiscal` (el domicilio de la ficha, por defecto) o `envio` (la dirección de envío predeterminada del sujeto; sin ella, la fiscal) |
| `conContacto` | «A/A persona» (la que recibe en la dirección de envío o el contacto principal); sí por defecto |
| `nombreComercial` | el nombre comercial en lugar de la razón social |
| `posicion` | en qué etiqueta de la primera hoja se empieza, para aprovechar una hoja ya empezada |
| `copias` | de 1 a 10 copias seguidas de cada etiqueta |

Cada etiqueta lleva el nombre, el de la dirección de envío si tiene, «A/A persona», la calle, «CP Población», la
provincia si no es la población y el país en mayúsculas si no es España. Los terceros sin dirección no salen y la
respuesta los nombra (`sinDireccion`); el PDF sin ninguna etiqueta se rechaza (`etiquetas.sin_terceros`). Hasta
5.000 etiquetas (`etiquetas.demasiadas`); formato, dirección, posición o copias fuera de rango se rechazan
(`etiquetas.formato_invalido`, `etiquetas.direccion_invalida`, `etiquetas.posicion_invalida`,
`etiquetas.copias_invalidas`). Archivo `etiquetas-{clase}-aaaammdd.pdf`.

### Mailing

`GET /informes/terceros/mailing` da los destinatarios entre los terceros del listado y `/mailing/csv` (permiso
`datos.exportar`) los exporta para combinar correspondencia (Email, Nombre, Contacto, Código, Población, Provincia,
Comunicaciones comerciales, Fecha). Entra quien **acepta** comunicaciones comerciales y tiene email (el mismo que
el listado: general, ficha, otro uso o contacto principal), sin repetir el email. Los que se quedan fuera se
cuentan por motivo, cada uno una vez y en este orden: no aceptan, sin indicar, sin email, email repetido.

`incluirSinIndicar=true` añade a los **clientes** sin indicar que no sean potenciales: la excepción del art. 21.2
LSSI (relación contractual previa y productos parecidos a los que compra, siempre que no se haya opuesto). Con
proveedores o acreedores se rechaza (`informe.mailing_sin_indicar_solo_clientes`). El ERP no envía el mailing: da
la lista para la herramienta de correo.

### Pantallas, datos y tests

React, en el **Listado de terceros**: filtro «Publicidad por email» y botones **Etiquetas** y **Mailing**.
«Etiquetas de correspondencia» elige la hoja, la dirección, las copias, el «A/A» y el nombre comercial, enseña la
hoja para pulsar la etiqueta en la que se empieza y una muestra de la primera, con cuántas etiquetas y hojas
salen y quién no tiene dirección; «Imprimir etiquetas». «Mailing» dice cuántos destinatarios hay de los del
listado y por qué se quedan fuera los demás, permite incluir a los clientes sin indicar, **Copiar emails** (para
pegarlos en CCO) y **Exportar CSV**. Clásica: lo mismo en el panel **Listado de terceros**.

Datos de demostración: Consultoría Nébula y Talleres Ebro aceptan, Marta Ruiz no, Bar La Plaza y el Ayuntamiento
sin indicar; Papelería Turia acepta.

Migración `ConsentimientoComunicaciones` (tres columnas en `sujeto`; los existentes quedan «sin indicar»).

**Tests:** unitarios `ComunicacionesComercialesTests` (6) y `CorrespondenciaTercerosTests` (13); integración
`CorrespondenciaTercerosEndpointsTests` (15 casos); React `correspondencia-terceros.test.tsx` (6) y 2 más en
`ContactoSujeto.test.ts`.

## Cuentas bancarias del tercero (T4a)

Las cuentas son del **sujeto** (la identidad fiscal) y las comparten todas sus fichas del mismo NIF: si
un NIF es a la vez cliente, proveedor y agricultor, sus cuentas se dan de alta una vez y las ven las
tres fichas. Antes cada ficha guardaba su propio IBAN y el sujeto tenía otra lista sin relación con
ellos; ahora hay una sola fuente.

`CuentaBancariaSujeto` { Iban, Bic, Entidad, Titular, **PredeterminadaCobros**, **PredeterminadaPagos**,
**Activa**, Notas }:

- **IBAN validado de verdad**: longitud del país, dígitos de control ISO 13616 (módulo 97) y, en los
  españoles, los dos dígitos de control del CCC. Se guarda sin espacios y se enseña en grupos de cuatro.
  Errores con el motivo: «El IBAN «ES76 …» no es válido: los dígitos de control no cuadran. Revisa que
  esté bien copiado.» (`CuentaIban` en `AlxorCore.Nucleo.Comun`, el mismo que usa Tesorería para las
  cuentas propias y Organización para el IBAN de cobro de la empresa).
- **Banco y BIC** se proponen a partir del IBAN con el maestro de entidades bancarias del grupo (T7e1, ver
  «Entidades bancarias»), sembrado con la lista estándar de 52 entidades españolas; lo escrito a mano manda. El BIC debe tener 8 u 11 caracteres.
- **Titular**, si la cuenta no está a nombre del propio tercero: va como beneficiario en las
  transferencias.
- **Una predeterminada por uso**: *cobros* (la que se domicilia en las remesas) y *pagos* (la de las
  transferencias y el confirming). Pueden ser la misma. Si no hay ninguna marcada, la primera activa
  pasa a serlo. Una cuenta **de baja** no puede ser predeterminada.
- Un IBAN **no se repite** en el mismo sujeto (índice único `ux_cuenta_bancaria_sujeto_iban`).
- Cuentas **fuera de SEPA** (p. ej. Suiza o Arabia Saudí) se pueden guardar, pero no se domicilian ni
  se pagan por transferencia SEPA.

### El IBAN de las fichas

`Cliente`, `Proveedor` y `Agricultor` ya no guardan IBAN. El campo `iban` de su API sigue existiendo
(para la UI clásica, la importación CSV y las integraciones) y es una **proyección**:

- **Leer**: el cliente devuelve su cuenta predeterminada para **cobros**; el proveedor y el agricultor,
  la de **pagos**.
- **Escribir** (alta, edición, importación): ese IBAN pasa a ser la predeterminada de su uso; si el
  sujeto ya lo tenía, se reutiliza esa cuenta (y se reactiva si estaba de baja). Un IBAN vacío no toca
  nada.
- Un IBAN que ya estaba guardado y no cambia no se vuelve a validar: una ficha con un IBAN antiguo mal
  escrito se puede seguir editando; la pestaña Bancos lo marca como **IBAN erróneo** para corregirlo.

### Migración `CuentasBancariasSujetoCompletas`

Pasa los IBAN de las fichas a cuentas del sujeto sin perder ninguno (probada ida y vuelta):

1. Normaliza IBAN y BIC de las cuentas existentes, copia la antigua marca única de predeterminada a
   cobros y pagos y borra las que no tenían IBAN.
2. Junta las cuentas repetidas del mismo sujeto (se queda la más antigua y suma sus marcas).
3. Crea la cuenta de cada IBAN de cliente, proveedor y agricultor que el sujeto aún no tuviera.
4. El IBAN del cliente pasa a ser la predeterminada de cobros; el del proveedor (o, si no hay, el del
   agricultor), la de pagos.
5. Deja como mucho una predeterminada por uso y completa la que falte con la primera activa.

Después borra las columnas `iban` de `cliente`, `proveedor` y `agricultor`. Un IBAN antiguo inválido se
conserva tal cual (no se pierde el dato). La vuelta atrás devuelve a cada ficha su IBAN.

### Dónde se usan

- **Remesas SEPA**: el recibo se domicilia en la cuenta del **mandato** vigente del cliente (ver
  «Mandatos SEPA» más abajo), con su BIC y su titular como deudor; un IBAN inválido o fuera de SEPA deja
  el recibo fuera con el motivo. El Cuaderno 19 clásico usa la cuenta predeterminada de cobros.
- **Transferencias SEPA y confirming**: el pago va a la cuenta de las condiciones del proveedor en la
  empresa o, si no fijan ninguna, a su cuenta predeterminada de pagos, con su **BIC** (`CdtrAgt`;
  `NOTPROVIDED` si no se conoce) y el **titular** como beneficiario. Se omite, con el motivo, el pago sin
  cuenta, con IBAN inválido o fuera de SEPA (T6c2b).
- **Regla «IBAN obligatorio»** de la personalización de campos: se aplica al guardar la pestaña Bancos
  para cada rol del sujeto (el acreedor sigue la regla del proveedor).

### API

- `GET /sujetos/{id}/bancos` — cuentas del sujeto (con `ibanFormateado`, `esSepa`, `ibanValido`) y las
  fichas que las comparten.
- `PUT /sujetos/{id}/bancos` `{ cuentas: [...] }` — guarda la lista completa de una vez: con `id` se
  modifica, sin `id` se crea, la que no viene se borra. Si una cuenta falla no se guarda ninguna
  (`cuenta.iban_invalido`, `cuenta.bic_invalido`, `cuenta.iban_repetido`,
  `cuenta.predeterminada_repetida`, `cuenta.baja_predeterminada`).
- `GET /comprobar-iban?iban=` — valida un IBAN y devuelve el formateado, el país, si es SEPA y el banco
  y BIC propuestos (la ficha lo llama al salir del campo).
- Siguen `GET/POST /sujetos/{id}/cuentas-bancarias` y `PUT/DELETE /sujetos/cuentas-bancarias/{bid}`
  para una cuenta suelta (la pantalla clásica de Sujetos).

### Pantallas

- **Pestaña Bancos** de las fichas React de cliente, proveedor y agricultor: tabla de cuentas (IBAN,
  banco, BIC, titular, uso) y editor de la cuenta abierta. El IBAN se comprueba al salir del campo
  (error en el propio campo y banco y BIC propuestos). Avisa de que las cuentas son comunes a las otras
  fichas del NIF. En el alta, la primera cuenta queda como predeterminada para el uso de la ficha; si
  el NIF ya existía, se cargan sus cuentas y no se quita ninguna.
- En la ficha de cliente, debajo de las cuentas, sus **mandatos SEPA** (ver la sección siguiente).
- **UI clásica → Sujetos**: la ficha del sujeto lista las cuentas con banco, BIC, titular y uso, y su
  editor tiene los mismos campos (antes una edición borraba las notas y las marcas).

### Tests

`CuentaBancariaTests` (validación de IBAN y BIC, entidad propuesta, marcas y bajas),
`BancosSujetoEndpointsTests` (guardado completo, errores sin guardar nada, proyección del IBAN en las
fichas que comparten NIF, agricultor, regla de obligatorio, comprobar-iban, importación CSV,
transferencia con BIC y titular, IBAN de la empresa), `BancosSujeto.test.ts` y
`fichas-terceros.test.tsx` (React).

## Entidades bancarias (T7e1)

Antes la entidad y el BIC de una cuenta salían de una lista fija de bancos españoles en el código: una caja
rural que no estuviera en ella, o cualquier banco extranjero, se quedaba sin entidad ni BIC, y no había dónde
guardar el teléfono o el gestor del banco. Ahora hay un **maestro de entidades bancarias** por grupo.

`EntidadBancaria` (del grupo, `RaizAgregadoGrupo`) { **Pais** (ISO, 2 letras; vacío = ES), **Codigo** (el de la
entidad en el IBAN), **Nombre**, **Bic**, **Telefono**, **Email**, **Web**, **Notas**, **Activa**, **Estandar** }.

- **Código de entidad en el IBAN** (`CuentaIban.Entidad`, `RevisarCodigoEntidad`) para 16 países: España,
  Portugal y Andorra 4 cifras (posiciones 5 a 8); Francia y Mónaco 5; Italia y San Marino 5 (posiciones 6 a 10,
  después del CIN); Alemania 8 (la BLZ); Austria, Suiza y Liechtenstein 5; Bélgica y Luxemburgo 3; Países Bajos,
  Reino Unido e Irlanda 4 letras. Con esos países el código es obligatorio y con su longitud. En otro país es
  opcional (hasta 11 letras y cifras) y la entidad no se reconoce por el IBAN: queda como ficha de contacto.
- **BIC**: 8 u 11 caracteres y **del mismo país** (letras 5 y 6), «El BIC CAIXESBBXXX es de España, no de
  Alemania».
- **Lista estándar**: la primera vez que se abre el maestro (o se da de alta una entidad) se siembran en el
  grupo las 52 entidades españolas de la lista (`Estandar = true`); si la lista crece en una versión, las nuevas
  se añaden la próxima vez sin tocar las que hay. De una estándar no cambian el país ni el código
  (`entidad_bancaria.codigo_estandar`), sí el nombre, el BIC y el contacto. Si se cambia el nombre o el BIC,
  queda marcada **Cambiada** y **Restablecer** vuelve a lo de la lista sin tocar el contacto.
- **Entidades propias**: una caja que falta, un banco extranjero. El código no se repite en el país
  (`entidad_bancaria.duplicada`, 409; índice único `ux_entidad_bancaria_grupo_pais_codigo` con filtro).
- **Bajas y borrado**: una entidad de baja deja de proponerse (las cuentas que ya la tienen conservan lo
  guardado). Las estándar no se eliminan (`entidad_bancaria.estandar`), ni las que tienen cuentas de terceros o
  de la empresa (`entidad_bancaria.en_uso`, con cuántas): se dan de baja.

### Quién lo usa

El directorio (`IEntidadesBancarias.DirectorioAsync` → `IDirectorioEntidadesBancarias.DeIban`) es el maestro
del grupo encima de la lista estándar: si el grupo tiene la entidad, manda la suya (o nada, si está de baja); si
no la tiene todavía (grupo sin sembrar), se usa la lista. Lo consultan:

- la pestaña **Bancos** de cliente, proveedor, acreedor y agricultor, `PUT /sujetos/{id}/bancos`, la importación
  y la cuenta que se crea desde la ficha (entidad y BIC propuestos al guardar);
- `GET /comprobar-iban` (lo que la pantalla enseña al teclear el IBAN);
- los **mandatos SEPA** (entidad de la cuenta) y la vista de contactabilidad;
- las **cuentas bancarias de la empresa** (Tesorería): el banco y el BIC al crear o cambiar el IBAN.

Queda fuera, a propósito: el BIC que ponen la remesa SEPA y el fichero de pagos para la cuenta **de la
empresa** cuando no lo tiene escrito (`AcreedorRemesa.Bic`, `CuentaCargoPago.Bic`) sigue saliendo de la lista
estándar. Las cuentas propias guardan el BIC al crearlas (ya con el maestro), y el IBAN de cobro de los datos de
la empresa (Organización) no pasa por Terceros. En SEPA el BIC es opcional.

### API

| Método | Ruta | Permiso | Qué hace |
|---|---|---|---|
| GET | `/entidades-bancarias?soloActivas=` | autenticado | lista del grupo (siembra la estándar), con `cuentas` de terceros en cada una |
| GET | `/entidades-bancarias/{id}` | autenticado | una entidad, con `nombreEstandar`/`bicEstandar` y `cambiadaRespectoDeLaLista` |
| GET | `/entidades-bancarias/{id}/uso` | `cliente.leer` | cuentas de terceros (titular, NIF, fichas, IBAN, uso) y de la empresa activa |
| POST | `/entidades-bancarias` | `empresa.ajustes` | alta de una propia |
| PUT | `/entidades-bancarias/{id}` | `empresa.ajustes` | cambia solo lo que se envía (`ActualizacionParcial`) |
| POST | `/entidades-bancarias/{id}/restablecer` | `empresa.ajustes` | nombre y BIC de la lista |
| DELETE | `/entidades-bancarias/{id}` | `empresa.ajustes` | elimina una propia sin cuentas |

### Pantallas

- **React → Maestros → Cobros y pagos → Entidades bancarias** (`/entidades-bancarias/:id?`): lista con país,
  código, entidad (marca *Cambiada* y *De baja*), BIC, origen (lista estándar o del grupo) y cuentas; filtros
  por columna, búsqueda y «Incluir las de baja». Ficha a página completa con pestañas **Datos** (país, código
  con su formato «4 cifras, posiciones 5 a 8 del IBAN», nombre, BIC, lo que dice la lista, notas, registro),
  **Contacto** (teléfono, email, web) y **Cuentas** (las de terceros con sus fichas y las de la empresa).
  Acciones *Restablecer*, *Dar de baja / de alta* y *Eliminar* (solo las propias). Sin `empresa.ajustes`, de
  solo lectura.
- **UI clásica → Ajustes → Condiciones comerciales → Entidades bancarias**: la lista, y cada fila abre la
  ficha React embebida (`/ficha/entidad-bancaria/{id}`).

### Persistencia y tests

Tabla `entidad_bancaria` (migración `EntidadesBancarias`), filtro multiempresa global por grupo. Tests:
unitarios `EntidadBancariaTests` (27: código por país para 11 países, validaciones, estándar que no cambia de código
y se restablece, directorio con el grupo encima de la lista, cuenta de tercero que toma entidad y BIC del
maestro); integración `EntidadesBancariasEndpointsTests` (9: siembra sin duplicar, propia y extranjera en la
comprobación de IBAN y en Bancos, duplicados, PUT parcial y restablecer, baja, borrado protegido, uso con fichas
y cuentas propias, aislamiento por grupo); React `entidades-bancarias.test.tsx` (10).

## Mandatos SEPA (T4b)

Antes el mandato era una referencia y una fecha sueltas en la ficha del cliente, iguales para todas las
empresas y sin cuenta ni esquema: la remesa ponía la secuencia a mano para todos los recibos y no sabía
si un cliente era B2B. Ahora el **mandato** es una entidad propia:

`MandatoSepa` { **Referencia** (UMR), **CuentaId**, **Esquema** (`Core`/`B2B`), **Tipo** (`Recurrente`/
`Unico`), **FechaFirma**, **FechaBaja** + motivo, Notas }.

- Es **de la empresa** (cada empresa del grupo tiene los suyos con su identificador de acreedor: RLS por
  empresa) y **del sujeto**, y apunta a **una de sus cuentas**. Un cliente puede tener varios: uno por
  cuenta, uno CORE y otro B2B, o uno nuevo que sustituye al anterior.
- **Referencia**: hasta 35 caracteres del juego SEPA (letras, números y `/ - ? : ( ) . , ' +`, sin
  empezar ni acabar en `/` ni con `//`). Se guarda tal cual se escribe y **no se repite en la empresa**,
  sin distinguir mayúsculas (`mandato.referencia_repetida`). Si se deja vacía se le pone **NIF del
  deudor + número**: `B12345678-001`, `B12345678-002`…
- **Cuenta**: del propio sujeto, activa, con IBAN válido y de la zona SEPA (`mandato.cuenta_baja`,
  `mandato.cuenta_invalida`, `mandato.cuenta_no_sepa`). Sin elegir, la predeterminada para cobros. Una
  cuenta con mandatos no se puede borrar de la pestaña Bancos (`cuenta.con_mandato`): se da de baja.
- **Fecha de firma**: no futura. Sin ella el mandato está *pendiente de firma* y no se domicilia.
- **Baja** (revocado o sustituido) con fecha y motivo; se puede **reactivar**. Un mandato que no se ha
  presentado nunca se puede **eliminar**; uno presentado, solo darse de baja (queda en el historial de
  las remesas).

### Estado y secuencia: salen de las remesas

El uso del mandato (adeudos presentados, primer y último cargo, IBAN y referencia del último) lo da
Tesorería a partir de las líneas de remesa (`IConsultaUsoMandatos`; las remesas y líneas anuladas no
cuentan; un adeudo devuelto cuenta como presentado para la caducidad, pero no para la secuencia). De ahí
sale:

| Estado | Cuándo |
|---|---|
| `Vigente` | firmado, con cuenta utilizable, no caducado y, si es de pago único, sin usar |
| `PendienteFirma` | sin fecha de firma |
| `SinCuenta` | su cuenta se eliminó, está de baja o ya no vale para SEPA |
| `Usado` | de pago único (OOFF) y ya presentado |
| `Caducado` | **36 meses** sin presentar adeudos (desde el último o, si nunca se usó, desde la firma) |
| `Baja` | revocado o sustituido |

- **Secuencia** del siguiente adeudo: `OOFF` si es de pago único; `FRST` si es el primero del mandato
  (sin contar los devueltos); `RCUR` los siguientes.
- **Modificación del mandato** (la que el banco del deudor tiene que conocer): si después de presentarlo
  cambia la **referencia**, el siguiente adeudo lleva la anterior (`OrgnlMndtId`); si cambia a otra
  cuenta **del mismo banco**, la cuenta anterior (`OrgnlDbtrAcct`); si cambia **de banco**, `SMNDA` y la
  secuencia vuelve a ser `FRST`.
- En un mandato ya presentado no se puede cambiar el esquema ni el tipo (`mandato.ya_usado`): se firma
  uno nuevo.

### Qué mandato usa la remesa

Entre los **vigentes** en la fecha de cargo y del esquema de la remesa: primero el de la cuenta
predeterminada para cobros y después el firmado más reciente. Si no hay ninguno, el recibo queda fuera
con el motivo del que más se acerca («su mandato MND-7 está pendiente de firma», «caducó el …», «es B2B:
va en una remesa B2B, no en una CORE», «el cliente no tiene mandato SEPA: créalo en su pestaña Bancos»).

### La referencia y la fecha de la ficha (compatibilidad)

`mandatoReferencia` y `mandatoFecha` del cliente siguen en su API (UI clásica, importación CSV,
integraciones) como **proyección** del mandato de la empresa activa: el activo de la cuenta
predeterminada para cobros o, si no, el más reciente. Al **escribirlos**: si el cliente no tiene mandato
se crea uno CORE recurrente en la cuenta de cobros; si lo tiene, se cambia su referencia o su fecha; si
en la misma edición cambió el IBAN de domiciliación, el mandato pasa a esa cuenta. Vacío no borra nada
(los mandatos se quitan desde Bancos). La ficha React ya no los envía: usa los mandatos directamente.

### Impreso del mandato

`GET /sujetos/mandatos/{mid}/pdf` genera la **orden de domiciliación** para que la firme el deudor, con
el texto legal del esquema (CORE con derecho a reembolso en 8 semanas; B2B sin él y con el aviso de que
el deudor debe registrarlo en su banco), los datos del acreedor (razón social, dirección e identificador
de acreedor de la empresa), los del deudor, el IBAN y BIC, el tipo de pago, la referencia y los huecos
de lugar, fecha y firma.

### Identificador de acreedor de la empresa

Ajustes → Datos de cobro valida ahora el **identificador de acreedor SEPA**: país, dígitos de control
(ISO 7064 módulo 97 sobre el identificador nacional, sin el sufijo) y, en los españoles, que el NIF
tenga 9 caracteres (`acreedor.identificador_invalido`, con el motivo). `IdentificadorAcreedorSepa` en `AlxorCore.Nucleo.Comun` también calcula el de un
NIF (`ES` + control + sufijo `000` + NIF). Una remesa con un identificador inválido no se genera
(`remesa.identificador_acreedor_invalido`).

### API

- `GET /sujetos/{id}/mandatos` — mandatos del sujeto en la empresa activa, con su cuenta (IBAN
  formateado, banco, BIC, titular), estado, adeudos presentados, primer y último cargo, caducidad,
  siguiente secuencia y modificación pendiente.
- `POST /sujetos/{id}/mandatos` `{ referencia?, cuentaId?, esquema, tipo, fechaFirma?, notas? }` — alta.
- `GET` / `PUT` / `DELETE /sujetos/mandatos/{mid}` — consultar, modificar, eliminar (si no se presentó).
- `POST /sujetos/mandatos/{mid}/baja` `{ fecha?, motivo? }` y `POST /sujetos/mandatos/{mid}/reactivar`.
- `GET /sujetos/mandatos/{mid}/pdf` — impreso para firmar.

### Pantallas

- **Pestaña Bancos** de la ficha React del cliente: tabla de mandatos (referencia, esquema y tipo,
  cuenta de cargo, firma, adeudos, estado y próxima secuencia) con *Editar* e *Imprimir*. El editor
  elige cuenta, esquema, tipo y fecha de firma, avisa si el mandato ya se presentó (lo que se comunicará
  al banco si se cambia la referencia o la cuenta) y permite dar de baja, reactivar o eliminar. En el
  **alta** del cliente el mandato se crea al guardar, en la cuenta elegida.
- **UI clásica**: la ficha de cliente mantiene referencia y fecha (la proyección).

### Persistencia

Tabla `terceros.mandato_sepa` (RLS por empresa; índice único `ux_mandato_sepa_referencia` sobre
`empresa_id, referencia`). La migración `MandatosSepa` convierte la referencia y la fecha de cada cliente
en un mandato CORE recurrente de su empresa en la cuenta predeterminada de cobros (nota «Traído de la
ficha del cliente.») y borra las columnas `mandato_referencia` y `mandato_fecha` de `cliente`; la vuelta
atrás las devuelve. En Tesorería, `MandatoEnAdeudos` añade a cada línea de remesa el mandato, su
referencia, el IBAN y la secuencia, y rellena las existentes. Probada ida y vuelta con datos.

### Tests

`MandatoSepaTests` (estados, secuencia, caducidad, modificaciones, referencias, elección del mandato y
proyección), `IdentificadorAcreedorSepaTests`, `RemesaAdeudosTests` (secuencia por línea),
`MandatosSepaEndpointsTests` (alta y referencia automática, ficha → mandato y cambio de IBAN, mandatos
por empresa, FRST → RCUR dentro de una remesa y entre remesas, OOFF consumido, separación CORE/B2B, sin
firma, caducado y de baja, modificaciones en el XML, impreso, identificador de acreedor y C19) y
`fichas-terceros.test.tsx` y `tesoreria2.test.tsx` (React).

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

## Maestro de tipos de cliente/proveedor (completado en T7d1)

Los clientes y proveedores se clasifican por **tipo**, elegido de un maestro propio. Es la forma en que
Hispatec agrupa terceros: el tipo sale en la ficha y en las listas, elige la cuenta en las reglas de
contabilización y decide a qué clientes se aplica un concepto adicional por defecto.

### Qué guarda

`CategoriaTercero`, por grupo (vale para todas sus empresas):

| Campo | Regla |
|---|---|
| Código | opcional, hasta 10 caracteres, sin espacios; único en el grupo (`tipo_tercero.codigo_duplicado`) |
| Nombre | obligatorio, hasta 100 caracteres; único en el grupo sin distinguir mayúsculas (`tipo_tercero.duplicado`). No se recorta: uno más largo da `categoria_tercero.nombre_largo` |
| Se aplica a (ámbito) | `Cliente`, `Proveedor` o `Ambos` |
| Criterio de uso | observaciones, hasta 500 caracteres: cuándo se asigna |
| Activo | un tipo desactivado ya no se ofrece al clasificar |
| Alta y modificación | fechas de registro |

El cliente y el proveedor siguen guardando el **nombre** del tipo, que es con lo que casan las reglas y
los cargos. Por eso el maestro mantiene ese nombre al día en todo lo que lo lleva.

### Reglas

- **Asignar un tipo** (cliente, proveedor, regla de contabilización, cargo por defecto): tiene que
  existir en el maestro, ser del lado correcto y estar activo. Los errores dicen cuál falla: «no
  existe», «no es de clientes/proveedores» o «está desactivado» (`cliente.tipo_desconocido`,
  `proveedor.tipo_desconocido`, `regla.tipo_desconocido`, `cargo.tipo_cliente_desconocido`). Se guarda
  el nombre tal como está en el maestro aunque se escriba con otras mayúsculas («mayorista» →
  «Mayorista»). Un tipo vacío es válido (sin clasificar).
- **Conservar el que ya lleva**: un tercero, una regla o un cargo con un tipo desactivado, o con un
  valor antiguo que no está en el maestro, se puede seguir editando sin tocar el tipo. Antes, desactivar
  un tipo impedía guardar la ficha de quien lo llevaba.
- **Reglas de ventas y de compras**: una regla de ventas solo admite tipos de clientes; una de compras,
  de proveedores (los de `Ambos` valen para las dos).
- **Renombrar** propaga el nombre nuevo, en la misma transacción y en todas las empresas del grupo, a:
  - los clientes y proveedores que lo llevan;
  - las reglas de contabilización (`regla_contabilizacion.tipo_tercero`);
  - las cuentas contables por tipo de artículos y familias (`cuenta_articulo.tipo_tercero`);
  - los conceptos adicionales por defecto de ese tipo de cliente (`cargo_abono_defecto.tipo_cliente_destino`);
  - los documentos pendientes de contabilizar (`documento_pendiente.tipo_tercero`, solo los
    `Pendiente`; los ya contabilizados no cambian).

  Antes, renombrar dejaba a todos ellos con un tipo que ya no existía y las reglas dejaban de casar.
- **Cambiar el ámbito** no puede dejar fuera a quien ya lo lleva: un tipo con clientes, reglas de ventas
  o cargos no deja de ser de clientes; uno con proveedores o reglas de compras no deja de ser de
  proveedores (409 `tipo_tercero.ambito_en_uso`).
- **Eliminar** solo se puede si nada lo lleva ni lo usa en ninguna empresa del grupo (409
  `tipo_tercero.en_uso`, con el detalle: «está en uso por 2 clientes, 1 proveedor y 1 regla de
  contabilización de ventas (Empresa)»). Si está en uso se desactiva, o se pasan antes sus terceros a
  otro tipo.
- **Pasar a otro tipo** (traspaso): mueve todos sus clientes y proveedores a otro tipo activo que valga
  para ellos, o los deja sin tipo. Errores: `tipo_tercero.traspaso_mismo`, `traspaso_destino` (no
  existe), `traspaso_inactivo` y `traspaso_ambito` (el destino no es de clientes o de proveedores y hay
  que mover alguno). Las reglas y los cargos no se tocan: se revisan en cada empresa.

### Cómo se calcula el uso

- Clientes y proveedores: consultas de Terceros (el filtro de grupo ya los limita al grupo).
- Reglas y cargos de cada empresa: la función SQL `alxor_uso_tipo_tercero(nombre)` (en
  `ComprobacionUsoSql`), que recorre las empresas del grupo actual y devuelve origen, empresa y cuántos.
  El renombrado usa `alxor_renombrar_tipo_tercero(anterior, nuevo)` del mismo modo. Las dos filtran por
  `empresa_id` además de por la variable de sesión.
- Contabilidad y Facturación comprueban el tipo a través del puerto `IConsultaTiposTercero` (Núcleo),
  que implementa Terceros: ningún módulo lee las tablas de otro.

### API

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/tipos-tercero?ambito=&soloActivos=` | lista, con cuántos clientes y proveedores lo llevan (el ámbito incluye los de `Ambos`) |
| `GET` | `/tipos-tercero/{id}` | un tipo |
| `GET` | `/tipos-tercero/{id}/uso` | sus clientes, sus proveedores y acreedores, y las reglas y cargos que lo usan por empresa |
| `POST` | `/tipos-tercero` | alta (código, nombre, ámbito, observaciones, activo). **201** |
| `PUT` | `/tipos-tercero/{id}` | modificación **parcial**: lo que no se envía se conserva. Renombrar propaga |
| `POST` | `/tipos-tercero/{id}/traspasar` | `{ destinoId }` (nulo = sin tipo); devuelve cuántos clientes y proveedores pasaron |
| `DELETE` | `/tipos-tercero/{id}` | 409 si está en uso |

`GET /clientes/siguiente-codigo` y `GET /proveedores/siguiente-codigo` dan el siguiente código libre
(para el botón «Siguiente» de la ficha).

### Pantallas

- **React** (*Maestros → Tipos de cliente/proveedor*, `/tipos-tercero/:id?`):
  - lista a página completa con código, tipo, a quién se aplica y cuántos clientes y proveedores lo
    llevan; búsqueda e «Incluir desactivados»;
  - ficha con pestañas:
    - **Datos**: código, nombre, «Aplicable a» (las opciones que dejarían fuera a quien lo lleva salen
      desactivadas con el motivo), criterio de uso y registro. Al cambiar el nombre avisa de dónde se va
      a sustituir.
    - **Uso**: tablas de clientes, de proveedores y acreedores y de reglas y cargos por empresa; «Pasar sus
      clientes y proveedores a» otro tipo (solo con el permiso de ajustes de la empresa).
  - Desactivar/Activar y Eliminar; si está en uso, eliminar explica dónde y no deja.
- **Interfaz clásica**: la lista de *Terceros → Tipos de cliente/proveedor* muestra código, uso y estado
  y abre la ficha React. La regla de contabilización elige el tipo de un desplegable que cambia con la operación
  (clientes en ventas, proveedores en compras) y conserva el que ya tenía.
- **Demo**: Empresa, Profesional (clientes y proveedores), Mayorista, Hostelería, Administración pública,
  Suministros y Minorista (desactivado), asignados a los clientes y proveedores de la demo, y una regla de
  compras para Suministros (cuenta 628).

### Persistencia y tests

- Migración de Terceros `TipoTerceroCodigo`: columnas `codigo` y `observaciones`, índice único
  `ux_categoria_tercero_grupo_codigo` (solo con código). Migración de Organización
  `FuncionesTipoTercero`: las dos funciones SQL.
- Unitarios `CategoriaTerceroTests` (código, longitudes, ámbito, mensajes de uso y de ámbito).
- Integración `TiposTerceroEndpointsTests` (código y PUT parcial, recuentos, renombrado en dos empresas
  con cliente, proveedor, regla, cargo y factura, borrado en uso, traspaso, ámbito, reglas),
  `TipoTerceroValidacionTests` (desactivado sin bloquear a quien lo lleva) y `CargosDefectoTests`.
- React `tipos-tercero.test.tsx` y, en la clásica, `interfazClasica.test.ts` (tipos de la regla).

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
- **Listado**: columna «Clase» (Proveedor / Acreedor, con su tipo).
- **Tipo de acreedor** y propuesta fiscal: ver [Acreedores: tipo y propuesta fiscal (T5b)](#acreedores-tipo-y-propuesta-fiscal-t5b).

Migración `ProveedorAcreedor` (columna `es_acreedor`).

## Comerciales / agentes

Maestro de **comerciales** del grupo: los **vendedores** de la casa y los **agentes externos**
(comisionistas que facturan sus comisiones). Se asignan a los clientes y cada factura guarda el comercial
que hizo la venta y, en cada línea, el **% de comisión** que le tocó al emitirla (T7b1). Hispatec lo
resuelve igual: agente en la ficha del cliente que arrastra el documento de venta, con comisiones por
artículo/familia y por cliente.

### Ficha

- **Identidad** (T1, «sujeto + rol»): el comercial es un rol del sujeto. Con NIF, comparte sujeto con las
  demás fichas del mismo NIF; sin NIF, tiene su propio sujeto sin identificar. La razón social es la del
  sujeto. Rol `comercial` en `GET /sujetos/{id}/roles`.
- **Datos**: **código** único por grupo (autonumerado, editable, hasta 12; parámetro de codificación
  `comercial`), nombre (ya **no** es único: dos comerciales pueden llamarse igual y los distingue el
  código), NIF validado, **clase** (`Vendedor` o `Agente`), **comisión general** (0–100 %), **cuándo gana la
  comisión** (`devengo`: al facturar, por defecto, o al cobrar; T7b2), **depende de** (responsable o jefe de
  ventas, otro comercial del grupo, sin ciclos), domicilio y país.
- **Agente**: elige su **ficha de acreedor** (la que recibirá sus facturas de comisiones). La ficha propone
  la del mismo NIF si existe («Usar su ficha de acreedor») o la crea en el momento como acreedor de tipo
  *Comisionista* con su propuesta fiscal («Crear su ficha de acreedor»). Un vendedor no puede tener acreedor
  (`comercial.acreedor_sin_agente`) y la ficha elegida debe ser un acreedor (`comercial.no_es_acreedor`).
- **Contacto y Personas**: los del sujeto (teléfonos, emails con uso, web, personas de contacto).
- **Comisiones particulares** (hasta 200 reglas, cada una con cliente, familia o ambos):

  | Regla | Se aplica a |
  |---|---|
  | cliente + familia | lo de esa familia (y sus subfamilias) vendido a ese cliente |
  | cliente | todo lo vendido a ese cliente |
  | familia | lo de esa familia y sus subfamilias, a cualquier cliente |
  | (ninguna) | la del artículo o, si no tiene, la de su familia; sin ninguna, la comisión general (A8a) |

  Gana la más concreta, en ese orden; entre reglas de familia, la de la familia más cercana al artículo.
  Sin regla repetida (`comercial.comision_repetida`), con ámbito (`comercial.comision_sin_ambito`) y con un
  cliente y una familia que existan (`comercial.comision_cliente`, `comercial.comision_familia`).
- **Clientes**: los clientes que atiende, con **traspaso** de todos o de los marcados a otro comercial (o a
  ninguno). No se traspasa al mismo (`traspaso_mismo`), a uno que no existe (`traspaso_destino`) ni a uno de
  baja (`traspaso_de_baja`).
- **Liquidaciones** (T7b2): lo pendiente de liquidarle en un periodo, liquidar (con la factura del agente
  como gasto a su ficha de acreedor) y sus liquidaciones con detalle, impreso y anulación. Ver
  [Comisiones → Liquidaciones](comisiones.md#liquidaciones-de-comisiones-t7b2).
- **Notas** (observaciones, hasta 2000).
- **Baja y reactivar** (con fecha), y **eliminar** si no está en uso (clientes, facturas, pedidos,
  presupuestos, albaranes, comerciales que dependen de él, liquidaciones de comisiones): `409 comercial.en_uso`
  con lo que lo usa.
  Eliminar un cliente quita sus comisiones particulares.

### En los documentos de venta

- La factura y el pedido toman el **comercial habitual del cliente** si no se indica otro. Un comercial
  **de baja** se omite si viene de la ficha y se rechaza si se elige (`factura.comercial_de_baja`,
  `pedido_venta.comercial_de_baja`).
- Al **emitir la factura**, cada línea guarda su `% de comisión` según las reglas del momento
  (`linea_factura.porcentaje_comision`) y la factura queda marcada (`factura.comision_congelada`): cambiar
  una regla después **no altera lo ya facturado**. Una línea sin artículo toma la regla del cliente o la
  general. Sin comercial, ninguna línea lleva comisión.
- La **rectificativa** conserva el % de la factura original en los artículos que corrige; un artículo nuevo
  toma la regla vigente.
- Los **tickets** no congelan comisión: en el informe cuentan con la comisión general del comercial.

### Pantallas

- React **Comerciales** (`/app/comerciales`): lista con filtro Todos/Vendedores/Agentes, buscador
  (código, nombre, NIF, responsable), «Incluir bajas» y columnas Código, Nombre, Clase, NIF, Depende de,
  Comisión y Clientes; ficha con pestañas **Datos · Contacto · Personas · Comisiones · Clientes ·
  Liquidaciones · Notas**. También en `/app/ficha/comercial/{id}` para la pantalla clásica (*Terceros →
  Comerciales / Agentes*), cuyo diálogo plano se ha retirado; `?pestana=liquidaciones&desde=&hasta=` la abre
  en Liquidaciones con ese periodo (botón «Liquidar» del análisis de comisiones).

### API

- `GET /comerciales?soloActivos=` (sin él, también los de baja) · `GET /comerciales/{id}` · `GET /comerciales/siguiente-codigo`.
- `POST /comerciales` (201) · `PUT /comerciales/{id}` (fusión parcial: lo omitido se conserva; `comisiones`
  sustituye la lista entera) · `DELETE /comerciales/{id}` (200 con lo eliminado, o 409 `en_uso`).
- `POST /comerciales/{id}/baja` · `POST /comerciales/{id}/reactivar`.
- `GET /comerciales/{id}/clientes` · `POST /comerciales/{id}/traspasar-clientes` `{ destinoId, clienteIds? }`
  (sin `clienteIds`, todos; `destinoId` nulo los deja sin comercial).

### Persistencia

Migración `Comerciales` (tabla `comercial` y `cliente.comercial_id`) y, en T7b1, `ComercialCompleto`
(columnas `codigo`, `nif_fiscal`, `sujeto_id`, `tipo`, `responsable_id`, `proveedor_id`, domicilio,
`observaciones`, `fecha_baja`; tabla `comercial_comision`; índice único `ux_comercial_grupo_codigo` en lugar
del de nombre) y, en T7b2, `ComercialDevengo` (`comercial.devengo`, `AlFacturar` en los existentes). Su relleno (`RellenoComerciales`) da a los comerciales existentes un código por antigüedad y
un sujeto propio, y deja de baja con fecha a los inactivos. En Facturación, `FacturaComisionLinea`
(`linea_factura.porcentaje_comision` y `factura.comision_congelada`).

## Agricultores / socios (completado en T7d2)

Maestro de **agricultores y socios** del grupo: el origen de la cadena agro-comercial. Es la persona
(física o jurídica) que **entrega mercancía** a la empresa para su manipulado y comercialización. A él se
le recepciona género, se le pagan **anticipos** y se le **liquida** el resultado de la venta (módulos que
se apoyarán en este maestro). Se modela como agregado propio, en paralelo a Cliente y Proveedor, para que
un mismo NIF pueda ser a la vez agricultor y, p. ej., cliente sin duplicar su identidad (`SujetoId`).

- **Identificación y domicilio**: nombre (obligatorio), explotación o nombre comercial, NIF validado, país,
  email y domicilio estructurado. El **IBAN** para abonarle anticipos y liquidaciones es su cuenta
  predeterminada para pagos (T4a).
- **Código** único por grupo (autonumerado y editable), parte significativa de la cuenta contable con
  **raíz 400** (acreedor por compra de mercancía agrícola): el código `7` → cuenta `40000007`.
- **Socio**: casilla «Es socio» + **número de socio**, **fecha de alta** y **baja como socio** (no anterior
  al alta). Un agricultor no socio solo entrega género; el socio pertenece a la cooperativa o SAT.
- **Clasificación** opcional por **actividad de negocio** (visibilidad por área, igual que proveedores).
- **Notas internas** (hasta 2.000 caracteres) y fechas de registro, alta, modificación y baja.

### Parte fiscal

| Campo | Regla |
|---|---|
| **Régimen de IVA** | `Reagp` (régimen especial de la agricultura, ganadería y pesca: no repercute IVA, se le paga la **compensación**) o `General` (repercute IVA). En un alta se propone por el NIF: sociedades (A, B, C, D), cooperativas (F) y SAT (V) no pueden estar en el REAGP (art. 124.Dos LIVA) y van a `General`. El REAGP tampoco cabe fuera de la península y Baleares (país distinto de ES o CP de Canarias, Ceuta o Melilla). |
| **Impuesto** | En el REAGP, un tipo de IVA del catálogo de clase *compensación agraria* (`REAGP12` agrícola o forestal, `REAGP105` ganadera o pesquera); en el general, uno *ordinario* o de *criterio de caja* (`IVA4` frutas y hortalizas, `IVA10` otros productos agrarios). Vacío = el propuesto para su régimen (`REAGP12` o `IVA4`). Se comprueba contra el catálogo de la empresa (puerto `IConsultaUsoIva`) al darlo de alta y al cambiar régimen o impuesto. |
| **Retención de IRPF** | 0–60 %, con **clave H** del 190: `H01` actividad agrícola o ganadera (2 %), `H02` engorde de porcino y avicultura (1 %), `H03` forestal (2 %), `H04` módulos (1 %). Con retención y sin clave se pone `H01`. En la ficha, elegir la clave propone su porcentaje. Hasta T7d3b las subclaves estaban corridas una posición; la migración `SubclavesHDel190` traduce las guardadas (ver [modelos de retenciones](modelos-retenciones-irpf.md)). |
| **Autofacturación desde** | Solo en régimen general: fecha del acuerdo por el que la empresa le expide las facturas (art. 5 RD 1619/2012). En el REAGP siempre se le expide el recibo de compensación. |

Migración `AgricultorCompleto`: añade `regimen`, `codigo_impuesto`, `clave_retencion`,
`autofacturacion_desde`, `proveedor_id` (índice único filtrado `ux_agricultor_proveedor`),
`fecha_baja_socio`, `observaciones` y `fecha_baja`. Las bases en uso se rellenan: régimen general con IVA4
si el NIF es de sociedad, cooperativa o SAT, o el domicilio está fuera del territorio del REAGP; la clave de
actividad agrícola o ganadera si tenía retención (hoy `H01`, tras `SubclavesHDel190`); fecha de baja = última modificación si estaba desactivado.

### Ficha de proveedor con la que se le compra

Las compras al agricultor (gastos, pedidos y facturas de compra) se hacen con una **ficha de proveedor de
su mismo NIF**. La ficha del agricultor la enlaza en *Fiscal → Se le compra con*:

- **Usar la de su NIF**: si su NIF tiene una sola ficha de proveedor libre, se ofrece; si tiene varias, hay
  que elegir una (sin elegir, la API responde 409 `agricultor.proveedor_elegir`).
- **Crear su ficha de proveedor**: si su NIF no tiene ninguna, se crea con su nombre, domicilio y parte
  fiscal (hace falta el NIF: `agricultor.proveedor_sin_nif`).
- No vale la ficha de otro NIF (`agricultor.proveedor_otro_nif`), la de un acreedor
  (`agricultor.proveedor_acreedor`) ni la que ya usa otro agricultor (409 `agricultor.proveedor_de_otro`).
- Mientras están enlazados, **la parte fiscal del proveedor la lleva el agricultor**: al guardar el
  agricultor se copian su régimen (REAGP → `Agricultura`), su impuesto como IVA por defecto, su retención y
  su clave. Cambiarlos en el proveedor da 409 `proveedor.fiscal_de_agricultor`; el resto de la ficha del
  proveedor (condiciones de compra, pago, 347, criterio de caja…) se sigue editando allí, y la ficha React
  del proveedor muestra esos campos bloqueados con el aviso (también al abrirla desde la lista).
- La ficha de proveedor enlazada no se puede eliminar (`proveedor.en_uso`); **Desvincular ficha**
  la suelta y su parte fiscal vuelve a editarse en el proveedor.
- Al enlazar (o guardar el agricultor) la ficha de proveedor **toma su domicilio** si no tenía ninguno
  (`Proveedor.CompletarDomicilioDeAgricultor`): el recibo y la autofactura lo necesitan. Un domicilio que ya
  tenga el proveedor no se pisa.

### Recibos de compensación y autofacturas (T7d3a)

Al comprarle con su ficha de proveedor, la empresa le expide el documento con su serie al registrar el gasto:
el **recibo de compensación** si está en el REAGP y la **autofactura** si está en régimen general con
*Autofacturación desde* anterior o igual a la fecha de la compra. Numeración, firma, impreso y reglas en
[Gastos · Recibo de compensación y autofactura](gastos.md#recibo-de-compensación-y-autofactura-t7d3a).

La ficha del agricultor tiene la pestaña **Recibos** (REAGP) o **Compras** (régimen general) cuando tiene
ficha de proveedor y el usuario puede ver gastos (`gasto.leer`): fecha, documento, concepto, precio o base,
compensación o IVA, retención, total, firma (fecha, *Sin firmar*/*Sin conformidad* o *Anulada*) e
**Imprimir**; el botón *Solo recibos sin firmar* (o *Solo autofacturas sin conformidad*) deja los
pendientes. Las anuladas se ven tachadas y no suman en el total.

### Bajas

Igual que el resto de terceros (T6a): **Dar de baja** (guarda la fecha) y **Reactivar** desde la ficha;
**Eliminar** solo si no se ha usado (cartera inicial de tesorería, subcuenta contable o documentos
pendientes de contabilizar: 409 `agricultor.en_uso`). Eliminar no toca su ficha de proveedor. Darlo de
baja tampoco: si ya no se le compra, la ficha de proveedor se da de baja aparte.

### API

- `GET /agricultores?incluirInactivos=` — lista del grupo (filtrada por actividad visible), con la ficha de
  proveedor enlazada (código, nombre y si está de alta).
- `GET /agricultores/buscar?texto=&incluirInactivos=&pagina=&tamanoPagina=` — búsqueda paginada.
- `GET /agricultores/{id}` · `GET /agricultores/siguiente-codigo`.
- `POST /agricultores`, `PUT /agricultores/{id}` (parcial: lo que no se envía se conserva).
- `POST /agricultores/{id}/baja`, `POST /agricultores/{id}/reactivar`, `DELETE /agricultores/{id}`.
- `POST /agricultores/{id}/proveedor` con `{ "proveedorId": … }` opcional; `DELETE /agricultores/{id}/proveedor`.
- `GET /proveedores` y `GET /proveedores/{id}` devuelven `agricultorId` y `agricultorNombre` cuando con esa
  ficha se le compra a un agricultor.
- Las escrituras exigen `gasto.gestionar`.

### Pantallas

- **React** (*Compras → Maestros → Agricultores*): lista a página completa con régimen e impuesto,
  retención con su clave, socio, ficha de proveedor y bajas a petición. La ficha tiene las pestañas Datos,
  Socio, Fiscal (con *Se le compra con*), Contacto, Personas, Direcciones, Bancos y Notas, y las acciones
  Dar de baja/Reactivar/Eliminar en el pie. Los errores de la API llevan a su pestaña.
- **Clásica** (*Datos maestros → Agricultores / Socios*): la lista enseña régimen, retención y ficha de
  proveedor, y abre la ficha React (`/app/ficha/agricultor/{id|nuevo}`); se retira su modal plano.

### Tests

- Unitarios `AgricultorTests` y `ProveedorDeAgricultorTests` (30): régimen propuesto y excluidos del REAGP,
  territorio, impuesto y clave, baja como socio, notas, enlace con el proveedor, copia de su parte fiscal y
  de su domicilio.
- Integración `AgricultoresEndpointsTests` (13): alta con régimen propuesto, impuesto del catálogo, enlace
  con creación, con la ficha de su NIF y con varias, bloqueo en el proveedor (ficha y lista), bajas y socio.
- React `agricultores.test.tsx` (13): lista, pestaña Fiscal, alta de una SAT, enlace y desenlace, baja,
  bloqueo de la ficha del proveedor y pestaña de compras (con ficha de proveedor y permiso).
- Recibos y autofacturas: ver [Gastos · Tests](gastos.md#tests).

## Zonas / rutas de reparto

Maestro de **zonas o rutas de reparto** del grupo: agrupa a los clientes (o a sus direcciones de envío) por
la ruta del camión que los sirve, con los días en que sale, quién la cubre y cómo se entrega.

- **Entidad `ZonaReparto`** (por grupo):
  - nombre único y código corto opcional (en mayúsculas, hasta 20);
  - **días de reparto**: varios días de la semana (1 = lunes … 7 = domingo), guardados como máscara de bits
    (`dias_reparto`, bit 0 = lunes); sin días = «sin días fijos». Calcula el **próximo reparto** desde una
    fecha y los días en texto («lunes, miércoles y viernes»);
  - **orden** para secuenciar las rutas (entero desde 0);
  - **transportista de la ruta** (opcional): debe existir; si está de baja no se puede asignar de nuevo;
  - **instrucciones de reparto** (hasta 1.000 caracteres);
  - estado **activa**.
  - Errores: `zona_reparto.nombre_vacio`, `nombre_largo`, `dia_invalido`, `orden_negativo`,
    `observaciones_largas`, `transportista_no_encontrado`, `transportista_de_baja`, `en_uso`.
- **Asignación**:
  - en la **ficha del cliente** (`ZonaRepartoId`, pestaña Comercial);
  - en cada **dirección de envío** del sujeto (`DireccionSujeto.ZonaRepartoId`): solo las de uso Envío
    (`direccion.zona_solo_envio`); la zona debe existir (`direccion.zona_no_encontrada`) y estar activa
    si se cambia (`direccion.zona_inactiva`). Si la dirección deja de ser de envío, pierde la zona.
- **Transportista propuesto en los documentos de venta** (`PropuestaTransportista`): al crear una factura o
  un pedido sin transportista, se propone, por este orden:
  1. el **transportista habitual** del cliente, si está activo;
  2. el de la **zona de la ficha** del cliente o, si no tiene, el de la zona de sus direcciones de envío
     (la predeterminada primero), si la zona está activa y su transportista también.
  Un transportista indicado en el documento siempre manda.
- **Uso y borrado**: una zona asignada a algún cliente o dirección de envío **no se puede eliminar**
  (409 `zona_reparto.en_uso`, con cuántos clientes y direcciones la usan): se **desactiva**, y deja de
  ofrecerse, pero lo ya asignado se conserva.
- **Pantallas**:
  - React *Ventas → Zonas de reparto*: lista con orden, código, días (L · X · V), próximo reparto,
    transportista, clientes y direcciones de envío; filtro por columna, «Incluir desactivadas».
  - **Ficha** con pestañas **Datos** (código, nombre, orden, días con botones L–D, transportista),
    **Instrucciones** y **Clientes** (los clientes por su ficha y por sus direcciones de envío, con
    dirección, quién recibe, teléfono y horario); acciones Desactivar/Activar y Eliminar.
  - Ficha del cliente → **Direcciones**: columna «Ruta» y, en las de envío, «Zona / ruta de reparto».
  - Vista rápida del cliente: zona con sus días y transportista (el habitual o «el de su ruta»).
  - La interfaz clásica lista las zonas y abre la ficha React.

### API

- `GET /zonas-reparto?soloActivas=` — lista (por orden y nombre) con días, texto, próximo reparto,
  transportista y uso (`clientes`, `direcciones`).
- `GET /zonas-reparto/{id}` — una zona; `GET /zonas-reparto/{id}/clientes` — clientes por ficha y por
  dirección de envío.
- `POST /zonas-reparto`, `PUT /zonas-reparto/{id}` — cuerpo `{nombre, codigo, diasReparto: [1,3,5], orden,
  transportistaId, observaciones, activa}`; se acepta aún `diaReparto` (un solo día) si no llega
  `diasReparto`.
- `DELETE /zonas-reparto/{id}` — 409 si está en uso.
- Contacto del sujeto: `zonaRepartoId` en cada dirección.

Migraciones `ZonasReparto` (tabla `zona_reparto` y columna `cliente.zona_reparto_id`) y
`ZonasRutasReparto` (`dias_reparto` como máscara, convirtiendo el `dia_reparto` anterior;
`transportista_id`, `observaciones` y `direccion_sujeto.zona_reparto_id`).

## Transportistas (T7c2a)

Maestro de **transportistas** del grupo: quién mueve la mercancía en pedidos, albaranes, facturas y cartas de
porte, el habitual de cada cliente y proveedor y el de cada ruta de reparto. Es un **rol del sujeto** (D4):
con NIF comparte identidad, contacto y bancos con el resto de fichas del mismo NIF (por ejemplo, su ficha de
acreedor).

- **Entidad `Transportista`** (por grupo):
  - **código** en mayúsculas (hasta 20), único en el grupo; sin código se le da el **siguiente correlativo**
    con el formato de códigos de la empresa (`IFormatoCodigos`, clave `transportista`);
  - **razón social o nombre** (hasta 150), único sin distinguir mayúsculas;
  - **NIF** (compactado: «b-1234.5678» → «B12345678») que lo enlaza a su **sujeto**; sin NIF, sujeto «sin
    identificar» propio;
  - **clase** (`TipoTransportista`): `Agencia` (agencia o paquetería), `Carretera` (transporte por carretera)
    o `Propio` (medios propios);
  - **autorización de transporte** (tarjeta MDP/MDL, hasta 30), **teléfono y email de tráfico**, **domicilio**
    (calle, CP con provincia, población, país) y **observaciones** (hasta 2.000);
  - **acreedor de portes** (`ProveedorId`): la ficha de proveedor con la que factura los portes; ha de existir
    y ser de tipo acreedor; con **medios propios** no cabe (nadie factura los portes);
  - **vehículos** (hasta 200): matrícula normalizada (sin espacios ni guiones, en mayúsculas, 4–12, con algún
    dígito) única en el transportista, clase (`Furgoneta`, `Rigido`, `Tractora`, `Semirremolque`,
    `Remolque`), marca y modelo, **tara** y **MMA** en kg (0–100.000, MMA ≥ tara) con la **carga útil**
    calculada, **frigorífico** y **en uso**;
  - **conductores** (hasta 200): nombre y apellidos, **DNI, NIE o pasaporte** (los españoles se validan con su
    letra; sin repetir), teléfono, permiso y certificados (p. ej. «C+E, CAP») y **en activo**;
  - **alta/baja** con fecha de baja.
  - Errores de la ficha: `transportista.nombre_vacio`, `nombre_largo`, `tipo_invalido`, `acreedor_propio`,
    `nif_largo`, `telefono_largo`, `email_invalido`, `autorizacion_larga`, `observaciones_largas`,
    `codigo_largo`, `codigo_repetido` (409), `duplicado`, `acreedor_no_existe`, `no_es_acreedor`; de la
    flota: `vehiculo_sin_matricula`, `matricula_invalida`, `matricula_repetida`, `vehiculo_tipo_invalido`,
    `vehiculo_peso_invalido`, `vehiculo_mma_menor`, `vehiculo_marca_larga`, `demasiados_vehiculos`,
    `conductor_sin_nombre`, `conductor_nombre_largo`, `conductor_documento_largo`,
    `conductor_documento_invalido`, `conductor_repetido`, `conductor_telefono_largo`,
    `conductor_permiso_largo`, `demasiados_conductores`.
- **Edición parcial**: el PUT solo cambia lo que trae; sin `vehiculos` o `conductores` se conservan. Los que
  llegan con su `id` mantienen el id, para que lo que los cite siga apuntando a ellos.
- **Uso**: rutas de reparto que cubre y clientes y proveedores que lo tienen como **habitual**
  (`GET /transportistas/{id}/uso`). **Traspaso** de todo a otro transportista de alta, o a ninguno
  (`transportista.traspaso_mismo`, `traspaso_destino`, `traspaso_de_baja`).
- **Bajas** (como cliente y proveedor):
  - **eliminar** solo si no está en ningún documento ni lo tiene asignado nadie: si no, 409
    `transportista.en_uso` diciendo dónde (habituales, rutas, facturas, albaranes y pedidos de venta y de
    compra) y se ofrece darlo de baja. Al eliminarlo se borran sus vehículos y conductores. La ficha de
    acreedor de portes no se puede eliminar mientras un transportista la use;
  - **de baja**: no se propone (habitual del cliente, ruta), se omite como habitual del proveedor y se
    rechaza si se indica en un documento nuevo: `factura.transportista_de_baja`,
    `pedido_venta.transportista_de_baja`, `pedido.transportista_de_baja` (compra), y en el albarán de
    venta o de compra otro que el del pedido (`albaranventa.transportista_de_baja`,
    `albaran.transportista_de_baja`). Lo ya pedido con él se sigue sirviendo, recibiendo y facturando.
- **Pantallas**:
  - React *Ventas → Transportistas*: lista con filtro por clase (Todos, Agencias, Carretera, Medios
    propios), búsqueda (también por matrícula), «Incluir bajas», código, clase, NIF, teléfono de tráfico,
    acreedor de portes, vehículos, conductores, rutas y clientes.
  - **Ficha** con pestañas **Datos** (código, nombre, NIF con aviso de identidad compartida, clase,
    autorización, teléfono de tráfico, «Facturación de portes como» con «Usar su ficha de acreedor» o «Crear su
    ficha de acreedor» y domicilio), **Contacto**, **Personas**, **Vehículos**, **Conductores**, **Rutas y
    clientes** (con «Traspasar todo a») y **Notas**; Dar de baja / Reactivar y Eliminar.
  - La interfaz clásica lista los transportistas y abre esta ficha.

### API

- `GET /transportistas?soloActivos=` — lista con acreedor, flota y uso (`rutas`, `clientes`,
  `proveedores`).
- `GET /transportistas/siguiente-codigo` — `{codigo}` que tomaría uno nuevo.
- `GET /transportistas/{id}` · `POST /transportistas` · `PUT /transportistas/{id}` (parcial) — cuerpo
  `{codigo, nombre, nifFiscal, tipo, autorizacion, telefono, email, calle, codigoPostal, poblacion,
  provincia, pais, proveedorId, observaciones, activo, vehiculos: [{id, matricula, tipo, marcaModelo,
  taraKg, mmaKg, refrigerado, activo}], conductores: [{id, nombre, documento, telefono, permiso,
  activo}]}`.
- `POST /transportistas/{id}/baja` · `POST /transportistas/{id}/reactivar` · `DELETE /transportistas/{id}`.
- `GET /transportistas/{id}/uso` · `POST /transportistas/{id}/traspasar` — `{destinoId}` (null = ninguno).
- Leer: permiso de lectura de clientes; escribir: ajustes de empresa.

### Persistencia

Migraciones `Transportistas` (tabla `transportista` y `cliente.transportista_habitual_id`) y
`TransportistaCompleto`: columnas `sujeto_id`, `tipo` (por defecto `Carretera`), `direccion_*`,
`autorizacion`, `proveedor_id`, `observaciones`, `fecha_baja`; tablas `transportista_vehiculo` (matrícula
única por transportista) y `transportista_conductor`; código único por grupo. El relleno
(`RellenoTransportistas`, en todas las empresas) pasa los códigos a mayúsculas, deja el más antiguo de cada
código repetido, da correlativos a los que no tienen, crea o enlaza el sujeto por NIF (y deja el NIF
compactado), crea un sujeto sin identificar para los que no tienen NIF y pone la fecha de baja de los
inactivos.

### Tests

Unitarios `TransportistaTests` (17: alta y normalización, validaciones, medios propios frente a acreedor,
código, baja, vehículos, conductores con DNI y NIE, ids conservados, identidad del sujeto); integración
`TransportistasEndpointsTests` (9: alta completa, correlativo y duplicados, flota y PUT parcial, acreedor de
portes, sujeto compartido, en uso y bajas, traspaso, traspaso a ninguno y bajas en documentos); React
`transportistas.test.tsx` (10) y la ficha embebida.
