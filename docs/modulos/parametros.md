# Parámetros de la instalación

Sección **Parámetros** (en *Administración*) para los ajustes tipados de la instalación. Core evita la
"bolsa" genérica de miles de parámetros clave/valor sin tipo (difícil de mantener) a favor de un modelo
**tipado**: parámetros estructurados por área cuando la configuración es compleja (codificación, series,
contabilidad…), y un **registro de ajustes** de catálogo cerrado para el resto de opciones simples
(decimales, divisa, flags). Ambos validan el valor; nada es texto libre sin reglas.

## Codificación de maestros (prefijo + longitud de código)

Fija el **prefijo** y la **longitud fija** del código autonumerado de cada maestro. El siguiente código es
el prefijo seguido del número rellenado con **ceros a la izquierda** hasta esa longitud (`0` = sin relleno,
el número tal cual). Afecta solo a los códigos **nuevos**; los existentes no se tocan.

- **Entidades**: `cliente`, `proveedor`, `agricultor` (sus códigos son únicos **por grupo**).
- **Longitud**: 0–12. **Prefijo**: hasta 6 caracteres (se normaliza a mayúsculas). **Prefijo + longitud
  ≤ 12** (tamaño de la columna de código de tercero).
- Ejemplo: prefijo `CLI` y longitud 5 → `CLI00001`, luego `CLI00002`… Sin prefijo y longitud 7 → `0000001`.

### Diseño

- Agregado **`ParametroCodificacion`** (`AlxorCore.Organizacion`), por grupo, único `(grupo, entidad)`.
  Guarda `Longitud` y `Prefijo` y sabe `Formatear(numero)` (prefijo + relleno con ceros; si el número ya
  es más largo, no se trunca). `Establecer(longitud, prefijo)` valida que prefijo + longitud ≤ 12.
- Puerto **`IFormatoCodigos`** (`AlxorCore.Nucleo.Aplicacion`): lo publica Organización (adaptador
  `AdaptadorFormatoCodigos`) y lo consume **Terceros** en `SiguienteCodigoAsync` de cliente, proveedor y
  agricultor. Sin parámetro, devuelve el número sin relleno (compatibilidad hacia atrás).
- El código autonumerado se guarda con **`EstablecerCodigoExacto`**, que conserva el relleno. El
  `EstablecerCodigo` normal (entrada manual) sigue **normalizando** (solo dígitos, sin ceros a la
  izquierda) para deduplicar lo que teclea el usuario; por eso se separan los dos caminos.
- API: `GET /parametros/codificacion` (prefijo y longitud por entidad, siempre las tres) y
  `PUT /parametros/codificacion` (lista `{entidad, longitud, prefijo}`). Permiso: *ajustes de empresa*.
- UI: *Administración → Parámetros*, con campos de longitud y prefijo por maestro y una vista previa en
  vivo («Ejemplo: 7 → CLI00007»).

### Tests

- Sin parámetro, el código no lleva relleno (`1`).
- Con longitud 7, cliente nuevo → `0000001`, y el siguiente → `0000002`.
- La longitud es independiente por maestro (cliente 4, proveedor 6 → `0001` / `000001`).
- El prefijo se antepone (`CLI` + longitud 5 → `CLI00001`); listar incluye el prefijo.
- Listar devuelve siempre las tres entidades (0 y sin prefijo por defecto).
- Longitud fuera de rango (0–12) y prefijo + longitud > 12 → 400.

## Registro de ajustes (catálogo tipado con resolución grupo/empresa)

Para las opciones **simples** (un valor por parámetro) Core usa un **registro de ajustes**: un catálogo
**cerrado y tipado** definido en código (`CatalogoAjustes`), no una bolsa abierta. Cada ajuste tiene
clave estable, sección, tipo (`Texto`/`Entero`/`Numero`/`Booleano`), valor por defecto y descripción.
Solo se **almacena el valor**, y únicamente cuando difiere del defecto.

**Resolución en cascada**: el valor efectivo es `override de empresa → valor de grupo → valor por
defecto del catálogo`. Así un holding fija un valor para todo el grupo y una empresa concreta puede
sobreescribirlo, sin duplicar configuración.

### Catálogo inicial

| Clave | Tipo | Defecto | Sección |
|-------|------|---------|---------|
| `decimales.precios` | Entero | 2 | General |
| `decimales.cantidades` | Entero | 2 | General |
| `divisa.funcional` | Texto | EUR | General |
| `general.unidad_medida` | Texto | UD | General |
| `ventas.precios_iva_incluido` | Booleano | false | Ventas |
| `ventas.iva_defecto` | Texto | IVA21 | Ventas |
| `ventas.impuesto_plastico_aparte` | Booleano | true | Ventas |
| `ventas.dias_validez_presupuesto` | Entero | 30 | Ventas |
| `ventas.dias_respuesta_reclamacion` | Entero | 15 | Ventas |
| `iva.gran_empresa` | Booleano | false | Impuestos |
| `correo.remitente_nombre` | Texto | — | Correo |
| `correo.responder_a` | Texto | — | Correo |
| `correo.firma` | Texto | — | Correo |

Ampliar el catálogo es añadir una `DefinicionAjuste` (una línea), sin tocar esquema ni migración.

### Consumidores del registro

- **IVA por defecto en ventas** (`ventas.iva_defecto`): al emitir una factura, una línea **sin código de
  IVA y sin artículo** (un concepto suelto tecleado a mano) toma este código como IVA. `EmitirFactura`
  lo resuelve vía `IAjustes` (cascada empresa → grupo → `IVA21`) y lo pasa al resolutor de líneas. Las
  líneas con artículo siguen tomando el IVA del artículo, y un código explícito en la línea siempre manda.
- **Correo por empresa** (`correo.*`): al enviar por email una factura, presupuesto, pedido o albarán, un
  `CompositorCorreo` (en `AlxorCore.Documentos`) resuelve estos ajustes y aplica el **nombre de remitente**,
  el **responder-a** y la **firma al pie** del cuerpo. El transporte SMTP (host/credenciales) sigue en la
  configuración del servidor (`appsettings`): los `correo.*` solo personalizan la identidad y la firma por
  empresa, sin secretos en la base de datos. La composición de la firma es un helper puro (`ComposicionCorreo`).

### Diseño

- Agregado **`Ajuste`** (`AlxorCore.Organizacion`), por grupo, con `EmpresaId` **nullable**: fila con
  empresa nula = valor de grupo; con empresa = override. Dos índices únicos **filtrados** (uno para
  `empresa_id IS NULL`, otro para `IS NOT NULL`) porque PostgreSQL trata los NULL como distintos.
- El valor se guarda como texto y se **valida contra el tipo** del catálogo al crear/modificar.
- Puerto **`IAjustes`** (`AlxorCore.Nucleo.Aplicacion`): lo publica Organización (adaptador
  `AdaptadorAjustes`) con lectores tipados (`ObtenerEnteroAsync`, `ObtenerBooleanoAsync`…) que ya
  aplican la cascada. Cualquier módulo lo consume sin acoplarse al almacenamiento.
- API: `GET /parametros/ajustes` (catálogo con valor de grupo, de empresa y efectivo),
  `PUT /parametros/ajustes` (lista `{clave, ambito, valor}`, ámbito `grupo`|`empresa`) y
  `DELETE /parametros/ajustes/{ambito}/{clave}` (revierte al nivel superior). Permiso: *ajustes de empresa*.
- UI: panel **Ajustes → Ajustes del sistema** (`cfg_ajustes_sistema`): lista el catálogo agrupado por
  sección con un control por tipo (casilla para booleanos, número o texto). El valor se fija **por empresa**;
  si se deja vacío hereda del grupo o del defecto (mostrado como pista). Guardar hace `PUT`/`DELETE` según
  corresponda.

### Tests

- Listar devuelve el catálogo con valores por defecto (sin overrides).
- Guardar en grupo fija el valor efectivo.
- El override de empresa prevalece sobre el de grupo.
- Eliminar el override de empresa revierte al valor de grupo.
- Clave desconocida, valor no válido para el tipo y ámbito inválido → 400.

## Cierre de periodos (V4e)

Pantalla **Cierre de periodos** (`/cierre-periodos`, en Impuestos › Configuración y en Ajustes › Empresa). Dice, por documento, hasta qué día está cerrado. Hasta ese día, **incluido**, no se
hacen, no se cambian ni se anulan: es lo que ya se ha declarado o se ha entregado a la asesoría. No sustituye al cierre contable del ejercicio, que está en Contabilidad.

| Documento | Con el periodo cerrado | Lo que sí se puede |
|---|---|---|
| Facturas y tickets | Ni emitir con esa fecha ni anular los de esas fechas | Rectificarlos con fecha de después |
| Facturas rectificativas | Ni emitir con esa fecha | |
| Albaranes de venta | Ni hacerlos, ni cambiar lo que llevan, el almacén o el día, ni anularlos | Ponerles precio, cambiar a quién se facturan y demás datos, facturarlos, cerrarlos sin factura y hacer una devolución |
| Devoluciones de clientes | Ni hacerlas, ni recibirlas con esa fecha, ni anular las que ya entraron | Abonarlas o cerrarlas sin abono |
| Albaranes de compra | Ni recibir mercancía con esa fecha | Facturar el pedido |
| Facturas de compra | Ni registrarlas con esa fecha, ni anularlas, ni cambiar su fecha o su proveedor | Completar el nº, el NIF, las notas y la forma de pago, y pagarlas |

- Se cierra todo de una vez («Cerrar hasta» y «Aplicar a todos») o cada documento por su lado. No se puede cerrar un día que aún no ha llegado (`bloqueo.fecha_futura`).
- **Pendientes**: lo que queda a medias hasta ese día, con su enlace: albaranes sin precio o por facturar, devoluciones por recibir o por abonar, facturas periódicas sin emitir, pedidos de
  compra recibidos sin su factura, cajas sin cerrar y documentos sin contabilizar. Lo recuerda; no impide cerrar.
- **Reabrir** pide confirmación y dice qué fechas quedan otra vez a mano. Queda anotado quién cerró o abrió cada documento la última vez, y cuándo.
- El que no puede hacer algo lee hasta qué día está cerrado y qué puede hacer en su lugar. Códigos: `{factura|ticket|rectificativa|canje|albaranventa|devolucion|albaran}.periodo_bloqueado`, 400 al hacer
  uno nuevo y 409 al tocar uno que ya existe.
- Las facturas de compra y los gastos no se cierran todavía: la factura de un proveedor puede llegar con fecha de un periodo ya cerrado y hay que registrarla en el actual. Irá con su fecha de registro, en Compras.

### Diseño

- Agregado **`BloqueoDocumento`** (`AlxorCore.Organizacion`), por empresa, único `(empresa, tipo)`: `FechaBloqueo` (vacía = abierto), `CambiadoPor` y `ActualizadoEn`.
- Puerto **`IControlBloqueoDocumentos.CerradoHastaAsync`** y sus extensiones `CierreDePeriodo.NoAdmiteAsync` (uno nuevo) y `NoDejaTocarAsync` (uno que ya existe), que dan siempre el mismo mensaje. Los usan
  Facturación y Compras.
- **`IPendientesDePeriodo`** (Núcleo): cada módulo dice lo que tiene a medias (`PendientesDeVentas`, `PendientesDeCompras`, `PendientesDeCajas`, `PendientesDeContabilidad`).
- API, con permiso de *ajustes de empresa*: `GET /parametros/bloqueos`, `PUT /parametros/bloqueos` (lista `{tipo, fecha}`; sin fecha, se abre; se guardan todos o ninguno) y
  `GET /parametros/bloqueos/pendiente?hasta=`.
- Migración `CierreConQuienLoHizo`.

### Tests

- `BloqueoDocumentoTests` (unitarias) y `BloqueoPeriodoTests` (integración): cada documento de la tabla, quién cerró y quién abrió, y lo que queda a medias.
- `cierre-periodos.test.tsx`.

## Conceptos adicionales que se aplican siempre

Los que la empresa pone a sus documentos de venta sin tener que escribirlos: ecotasa, gastos de gestión, seguro, descuento comercial… Cómo se calculan, a dónde van
(aparte, dentro del precio o solo como coste) y en qué documento entran está en `conceptos-adicionales.md`.

- **A quién.** El ámbito de cada uno decide a quién alcanza: **a todos** (`Global`), **a los de un tipo** (`TipoCliente`) o **a un cliente** (`Cliente`). A cada cliente le llegan
  los de todos, los de su tipo y los suyos, por su orden.
- Son **por empresa** y se pueden **desactivar**. Lo que se cambie vale para los documentos nuevos.
- `OmitirCargosDefecto` deja un documento sin ellos.

### Diseño

- Agregado **`CargoAbonoDefecto`** (`AlxorCore.Facturacion`), por empresa: `DatosCargo` y su ámbito. `TipoCliente` exige el tipo (texto, casa con `Cliente.Tipo` sin distinguir
  mayúsculas) y `Cliente`, el id. `AplicaA(clienteId, tipoCliente)` resuelve la pertenencia. `CargosDeVenta.PorDefectoAsync` da los que le tocan a un cliente.
- Persistencia: `cargo_abono_defecto` (migraciones `CargoAbonoAmbito` y `CargosEnElPrecio`).
- API: `/parametros/cargos-defecto`. Permiso: *ajustes de empresa*.

### Tests

- Crear y listar; concepto/IVA obligatorios, valor negativo y porcentaje > 100 → 400.
- Un cargo fijo de 10 sobre una base de 100 → base 110, total 133,10.
- Un abono del 10% → base 90, total 108,90.
- `OmitirCargosDefecto` y un cargo desactivado no se aplican.
- Ámbito: dominio (validación de destino por ámbito, cascada `AplicaA`) e integración (un cargo por
  tipo de cliente solo alcanza a ese tipo; uno por cliente, solo a ese cliente).

## Referencia: los parámetros de Hispatec

Como referencia de dominio (no copia), Hispatec gestiona los parámetros con una **tabla central
`Parametros`** de decenas de miles de filas por empresa/sección (clave/valor/tipo/descripción), más
`ParametrosEntorno` y **cientos de tablas `Configuracion*` tipadas** por subsistema (fiscal 347/349,
retenciones, VeriFactu, riesgo, auditoría, impresos/etiquetas/contadores, menús, integración con
terceros, cuentas de cierre/resultado, parametrización de cultivo…), y una **codificación por
segmentos/máscara** (`CodificacionArticulos`, `CodificacionConceptos`). Su `ParametrosEntorno` resuelve
cada valor por una jerarquía **GrupoEmpresarial → Empresa → Centro → Usuario** con override por nivel.

Core toma la idea de parámetros tipados por área y la **resolución en cascada** (hoy grupo → empresa, en
el registro de ajustes), pero evita la bolsa genérica masiva y sin tipo: el catálogo es cerrado y tipado.
*Posibles evoluciones futuras: niveles de resolución adicionales (centro, usuario); código por segmentos
(prefijo + máscara), no solo longitud.*
