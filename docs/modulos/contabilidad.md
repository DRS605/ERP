# Módulo Contabilidad (partida doble)

Contabilidad por **partida doble**: plan de cuentas (PGC), **asientos** que cuadran, **libro diario**,
**libro mayor** y **balance de sumas y saldos**. Es la "capa 2" de la contabilización: se enchufa en
el puerto `IContabilizador` del módulo Recepción, de modo que contabilizar una factura de proveedor
puede además generar su asiento, según el **modo de contabilidad** de la empresa. Multiempresa (RLS).

## Modo de contabilidad (por empresa)

Cada empresa elige su modo (`GET`/`PUT /contabilidad/modo`):

- **Simple** (por defecto): contabilizar = registrar un **gasto** con IVA soportado (Libro de IVA,
  303/130). Es lo que necesita un autónomo. No genera asientos ni usa el panel de pendientes.
- **Completo**: además del gasto, genera el **asiento** de partida doble (libro diario y mayor).

El adaptador `ContabilizadorSegunModo` implementa el puerto `IContabilizador` de Recepción y registra
el gasto; el **asiento** ya no se genera aquí en línea, sino a través de la **cola de
contabilización** (ver abajo). Así, activar la partida doble **no cambia** el flujo de recepción ni el
de gastos.

## Contabilización diferida y panel del contable

Cumpliendo la petición de que **las facturas no contabilicen por defecto**, en modo Completo cada
documento (factura emitida, gasto, factura recibida) se **encola** como *documento pendiente de
contabilizar* en vez de asentarse al instante. El contable dispone de un **panel único**
(`GET /contabilidad/pendientes`) donde:

- revisa cada documento (venta/compra, tercero, base, IVA, total);
- ajusta la **fecha de registro** —editable, imprescindible para las **facturas recibidas** que
  llegan fuera de plazo y deben registrarse en otro periodo— con
  `PUT /contabilidad/pendientes/{id}/fecha-registro`;
- **contabiliza** los que elija de una vez (`POST /contabilidad/pendientes/contabilizar`), generando
  cada asiento con su fecha de registro (el ejercicio se deriva de esa fecha). El lote es
  **tolerante**: si un documento no se puede contabilizar (periodo cerrado, asiento descuadrado…) se
  queda pendiente y los demás se contabilizan igualmente. La respuesta es
  `{ contabilizados, errores: [{ id, referencia, codigo, mensaje }] }`;
- ve **por qué** no se contabilizó un documento: el pendiente guarda su `ultimoError` (también cuando
  falla la contabilización automática) y lo limpia al contabilizarlo;
- ve el **asiento que saldría** (`GET /contabilidad/pendientes/{id}/propuesta`), con la cuenta de cada
  apunte, de dónde sale («Familia «Libros»», «Cuenta de gasto del proveedor», «Regla de tipo «Suministros»»),
  si se dará de alta en el plan y, si no se puede contabilizar, por qué. No guarda nada;
- fija una **cuenta de gasto o de ingreso para todo el documento** (`cuentaResultado`; vacía = cada línea
  a la de su artículo) con `PUT /contabilidad/pendientes/{id}/cuenta`.

En la interfaz React es la pestaña **«Pendientes»** de Contabilidad: la lista con selección y, al abrir
un documento, su asiento propuesto, que se vuelve a calcular al cambiar la fecha o la cuenta. En la
clásica, el panel de Contabilidad tiene «Ver asiento» en cada documento.

La referencia del pendiente de un gasto es `Fra. {nº de la factura del proveedor} · {concepto}`.
Referencia y clasificación se recortan a 80 caracteres y el tercero a 200 al crear el pendiente
(`DocumentoPendiente.LongitudMaxima*`): antes un concepto de más de 80 hacía fallar el encolado y el
gasto nunca llegaba al panel.

El puerto compartido `IColaContabilizacion` (en `AlxorCore.Nucleo`) recibe los documentos desde
Facturación, Gastos, Recepción y Compras sin que esos módulos conozcan Contabilidad. Su
implementación (`EncolarDocumento`) crea el pendiente y —solo si la empresa activó la
**contabilización automática** (`PUT /contabilidad/contabilizacion-automatica`)— genera el asiento en
el acto. En modo Simple la cola es un no-op (esas empresas solo llevan Libro de IVA).

## Asiento de una factura de proveedor (modo Completo)

Para una factura de base `B`, IVA `i %` y retención `r %`:

| Cuenta | Debe | Haber |
|---|---|---|
| `629` Otros servicios (gasto) | `B` | |
| `472` H.P. IVA soportado | `B · i%` | |
| `4751` H.P. acreedora por retenciones | | `B · r%` |
| `400` Proveedores | | `B + B·i% − B·r%` |

## Asiento de una factura de venta (modo Completo)

| Cuenta | Debe | Haber |
|---|---|---|
| `430` Clientes | `B + B·i% − B·r%` | |
| `473` H.P. retenciones y pagos a cuenta | `B · r%` | |
| `705` Prestaciones de servicios (ingreso) | | `B` |
| `477` H.P. IVA repercutido | | `B · i%` |
| `4771` H.P. IVA repercutido, recargo de equivalencia | | `B · re%` (solo si hay recargo) |

El cliente debe `B + B·i% + B·re% − B·r%`. El recargo de equivalencia llega en
`DocumentoContabilizable.CuotaRecargo` desde la factura y el ticket; antes no viajaba y el asiento
descuadraba por su importe, así que esas facturas no se contabilizaban nunca.

Un **suplido** (lo pagado por cuenta del cliente) suma en lo que debe y va al haber de su cuenta, o de la `555` si no lleva otra. Al pagarlo se carga en esa misma, y con
la factura queda saldada. Ver [conceptos adicionales](conceptos-adicionales.md#suplidos-v4c3).

Ambos asientos **cuadran** por construcción (Σ debe = Σ haber). El número es correlativo por empresa y
ejercicio (el ejercicio se deriva del año de la **fecha de registro**).

**Rectificativas y anulaciones.** La rectificativa se contabiliza por la **diferencia** con la factura
que sustituye; si la rebaja, los importes del documento son negativos y cada apunte negativo pasa a la
columna contraria (un Debe de −48,40 en la 430 es un Haber de 48,40), así que el asiento sigue
cuadrando y sin importes negativos. Anular una factura o un ticket ya asentados genera el
**contrasiento** (origen `Anulacion`); si aún estaban pendientes, el documento pendiente se cancela.

## Cuenta de gasto del proveedor (T6c2b)

Las condiciones del proveedor en la empresa pueden fijar su **cuenta de gasto** (grupos 6 o 2, de 3 a 12
dígitos). El gasto, el gasto aprobado más tarde y el albarán de compra contabilizado la mandan en
`DocumentoContabilizable.CuentaResultado`, que el pendiente guarda (`documento_pendiente.cuenta_resultado`).
Al construir el asiento se usa en las líneas cuyo artículo no tiene cuenta propia, por delante de las
reglas (ver «Qué cuenta lleva cada línea»).

Una cuenta que aún no está en el plan (la del proveedor, la de un artículo o familia, o la fijada en el
documento) **se da de alta al contabilizar**:

- si cuelga de una cuenta del plan (la más larga de la que es prefijo), se crea como subcuenta con el
  nombre «{nombre de la madre} · {proveedor}» (p. ej. `62900077` «Otros servicios · Asesoría Norte»);
- si su cuenta de tres dígitos es del **PGC** de los grupos 2 o 6 (`PlanGeneralContable`, con los
  nombres oficiales), se crea esa cuenta y, si es más larga, la subcuenta (p. ej. `625` «Primas de
  seguros» y `62500001` «Primas de seguros · Mutua Agraria»);
- si no es ninguna de las dos, el pendiente no se contabiliza (`contabilizacion.cuenta_inexistente`) y
  dice por qué.

Por eso las condiciones solo aceptan cuentas que existen o pueden darse de alta (`PlanContable.Admite`),
y la lista para elegirlas es `GET /contabilidad/cuentas-gasto`: las de los grupos 6 y 2 del plan
(`enPlan: true`) más las del plan básico y las del PGC que aún no están (`enPlan: false`).

**El contable decide al final.** Mientras un documento está pendiente puede fijarle una cuenta, que va
por delante de todas las demás y recibe toda su base (`cuenta_manual`):

- `PUT /contabilidad/pendientes/{id}/cuenta` con `{ cuenta }` (`null` o vacía la quita);
- mal escrita (no son de 3 a 12 dígitos) → 400 `pendiente.cuenta_invalida`;
- que no existe ni puede darse de alta → 400 `pendiente.cuenta_inexistente`;
- ya contabilizado → 409 `pendiente.ya_contabilizado`; de otra empresa o inexistente → 404.

La factura de compra que regulariza un albarán contabilizado sigue saldando la `4009` por lo ya
reconocido: la cuenta de gasto solo recibe la base restante, así que el gasto no se duplica.

## Qué cuenta lleva cada línea (A3b)

El documento llega con su base **repartida por artículo** (`DocumentoContabilizable.Lineas`: artículo,
base, base ya reconocida en albaranes y descuento), y cada parte busca su cuenta de ingreso o gasto. Antes
toda la base iba a la cuenta de la familia del **primer** artículo: una factura con libros y formación
asentaba los dos ingresos en la misma cuenta. Orden, de más a menos:

1. la fijada por el contable en el documento;
2. la del **artículo** o la **familia más cercana** que tenga una (artículo → plantilla de la variante →
   familia → familia de la que cuelga…); en cada nivel, la del **tipo** del cliente o proveedor y, si no,
   la general. En una devolución se buscan antes las cuentas de devoluciones de todos esos niveles;
3. en compras, la **cuenta de gasto del proveedor**;
4. las **reglas de contabilización** (abajo);
5. la general: `705` en ventas y `629` en compras.

Las líneas que acaban en la misma cuenta se juntan en un apunte. Las cuentas de artículos y familias se
mantienen en su ficha, por empresa: ver [Catálogo · Cuentas contables](catalogo.md#cuentas-contables-por-empresa-a3b).
`ResolverCuentasReglas` implementa el puerto `IResolverCuentas` y `PosterDocumento` construye el asiento,
el mismo para contabilizar y para la propuesta.

- **Descuento de cabecera y pronto pago**: se reparten entre las líneas en proporción a su importe.
- **IGIC**: su cuota va a `4727` (soportado) o `4777` (repercutido), aparte del IVA; se dan de alta al usarlas.
- **Rectificativa**: cada artículo, por la diferencia con la factura original.
- **Albaranes** de venta y de compra: también por líneas y con el tipo del cliente o del proveedor, así que
  usan las mismas cuentas que usará su factura.

## Impuesto de los envases de plástico (A7f)

El que se repercute al vender un envase que fabrica la empresa no es ingreso suyo: va al haber de la `4755` («H.P. acreedora por impuesto
sobre los envases de plástico»), que se da de alta al usarla. Igual si va dentro del precio: se separa de la venta. El albarán
contabilizado lo deja para la factura, y la rectificativa asienta la diferencia. El de los envases comprados es más coste de la compra.
Cada trimestre se declara en la pantalla del [modelo 592](modelo-592.md), que propone su asiento, el del pago y el de su anulación.

## Reglas de contabilización (cuenta por familia / tipo)

Para lo que no tiene cuenta en su artículo, su familia ni su proveedor. Cada regla fija una cuenta para
una combinación de:

- **Familia del artículo** (vale también para sus subfamilias; gana la más cercana), y/o
- **Tipo del tercero** (campo `tipo` del cliente/proveedor).

Una regla con familia gana a una sin ella y, dentro de la misma familia, la que además lleva tipo. La
cuenta de una regla debe existir en el plan de la empresa.

Ejemplos: ventas de familia «Mercaderías» → `700`; compras de proveedores tipo «Profesional» → `623`;
ventas de familia «Formación» a clientes tipo «Intracomunitario» → una cuenta específica.

## Cuenta de Pérdidas y Ganancias

`GET /contabilidad/pyg?ejercicio=` calcula la **cuenta de resultados** a partir del libro diario:

- **Ingresos** = cuentas del **grupo 7** por su saldo acreedor (`haber − debe`).
- **Gastos** = cuentas del **grupo 6** por su saldo deudor (`debe − haber`).
- **Resultado del ejercicio** = total ingresos − total gastos (positivo = beneficio, negativo = pérdida).

Es una vista analítica por cuenta (no el modelo oficial con todos los epígrafes normalizados); las
líneas con importe cero se omiten.

En la PyG normalizada (`/contabilidad/cuentas-anuales`) la variación de existencias de productos terminados y en curso
(cuentas `71`) tiene su epígrafe, el 2; la de mercaderías y materias primas (`61`) va en aprovisionamientos.

## Balance de situación

`GET /contabilidad/balance-situacion?ejercicio=` clasifica las cuentas patrimoniales por **masas** del
PGC (simplificación por grupo/subgrupo, no el modelo oficial):

- **Activo no corriente** (grupo 2, inmovilizado) y **activo corriente** (grupo 3 existencias, grupo 5
  tesorería con saldo deudor, deudores del grupo 4).
- **Patrimonio neto** (subgrupos 10–13 y la cuenta de resultado 129) y **pasivo** (resto del grupo 1,
  acreedores del grupo 4, grupo 5 con saldo acreedor).
- Las cuentas de gestión (grupos 6 y 7) **no** van al balance.

Para que **cuadre también antes del cierre**, si la cuenta `129` aún no tiene saldo se añade una línea
provisional *«Resultado del ejercicio»* en el patrimonio neto por el resultado de la PyG (como hace
cualquier software contable). El campo `cuadra` indica si el total activo iguala al total de patrimonio
neto + pasivo.

## Regularización de existencias (A3c1)

Las compras van a gasto (grupo 6) según se facturan. Para que el resultado y el balance digan la verdad, a una fecha —fin de
mes, de trimestre o de ejercicio— se llevan los libros a lo que **vale el almacén** ese día. Pestaña «Existencias» de
Contabilidad en React; «Regularizar existencias», junto al cierre, en la clásica. Solo en modo Completo.

1. **Se valora el almacén a esa fecha** con el método de la empresa (estándar, última compra, PMP o FIFO): ver
   [Inventario · Valoración](inventario.md#valoración-de-existencias-a3c1).
2. **Cada artículo va a su cuenta de existencias**: la suya, la de su familia o la de la familia de la que cuelga. Si no hay
   ninguna, la de su clase (mercadería `300`, materia prima `310`, producto terminado `350`…). Si el **almacén** en que está lleva
   la suya (AL6b), manda esa; la variación sigue siendo la del artículo o su familia y, si no la tienen, la que le empareja el PGC.
3. **Por cada cuenta se propone lo que falta**: se da de baja su saldo en libros (existencias iniciales) y de alta lo que vale
   el almacén (finales), contra su **cuenta de variación**. Si el artículo o la familia no tiene una, es la que el PGC empareja:
   `30`→`610`, `31`→`611`, `32`→`612`, `33`→`710`, `34`→`711`, `35`→`712`, `36`→`713`.

   | | Debe | Haber |
   |---|---|---|
   | Existencias iniciales (lo que hay en libros) | `610` | `300` |
   | Existencias finales (lo que vale el almacén) | `300` | `610` |

- **Lo que queda en cada cuenta se puede cambiar** antes de contabilizar: para existencias que no se llevan por almacén (se
  deja su saldo) o cuando el recuento del asesor es otro. Se guardan los dos importes, el calculado y el que quedó.
- **Avisa** de los artículos con stock negativo (no se valoran) y de los que no tienen coste (valen 0), y si los artículos de una
  misma cuenta tienen distintas cuentas de variación.
- **Una por fecha y siempre hacia delante**: no se regulariza a una fecha futura, anterior o igual a la última, ni en un
  ejercicio o periodo cerrado. Para cambiarla se **anula la última**, que hace su contrasiento con la misma fecha.
- Cada regularización guarda los artículos con los que se calculó (cantidad, coste, valor y cuenta), así que el detalle sigue
  siendo el de aquel día aunque después cambien los movimientos.
- **Al cerrar el ejercicio** la interfaz clásica avisa si las existencias no están regularizadas a 31/12. No lo impide: una
  empresa puede no llevar almacén.
- El **deterioro** de existencias (cuentas `39`) no entra: se asienta a mano.

## Consumo interno (A3c2a)

Un [consumo interno](inventario.md#consumo-interno-a3c2a) del almacén llega a los pendientes como un documento más (sentido
`Interno`, origen `Consumo`), si el artículo o su familia tienen **cuenta de consumo**. Su asiento lleva el coste a esa cuenta
contra la **variación de existencias** del artículo:

| Apunte | Debe | Haber |
|---|---|---|
| Cuenta de consumo (p. ej. `62900001` material de oficina) | coste | |
| Variación de existencias (`610`, `611`, `612`…) | | coste |

Las cuentas del grupo 3 no se tocan: solo las mueve la regularización. Así el resultado no cambia (la compra ya fue a su cuenta
de compras y lo que falta en el almacén ya sale por la variación), pero el gasto queda donde se quiere ver. Sin cuenta de
consumo no hay asiento: el coste se queda en la variación. En el propio documento se puede fijar otra cuenta. Al anular el
consumo, su pendiente se cancela o, si ya tenía asiento, se hace el contrario.

## Cierre de ejercicio

`POST /contabilidad/cierre?ejercicio=` cierra un ejercicio en **tres asientos** (solo modo Completo, y de
forma transaccional):

1. **Regularización** (fecha 31/12, origen `Regularizacion`): salda los grupos 6 y 7 contra la cuenta de
   resultado `129`. El saldo de la 129 pasa a ser el beneficio (acreedor) o la pérdida (deudor).
2. **Cierre** (fecha 31/12, origen `Cierre`): salda **todas** las cuentas patrimoniales (grupos 1–5,
   incluida la 129) dejándolas a cero.
3. **Apertura** (fecha 1/1 del ejercicio siguiente, origen `Apertura`): reabre esos mismos saldos con el
   asiento inverso, de modo que el nuevo ejercicio arranca con el balance de cierre.

La respuesta (`CierreEjercicioDto`) devuelve el `resultado` y los ids de los tres asientos. **No se puede
cerrar dos veces** (409 `cierre.ya_cerrado`) ni cerrar un ejercicio **sin movimientos**
(400 `cierre.sin_movimientos`).

## Cierre de periodos (bloqueo contable)

Además del cierre anual, la empresa puede **bloquear la contabilidad hasta una fecha** para impedir
asientos retroactivos en periodos ya declarados (mes o trimestre). Es la garantía de integridad que
exige una auditoría: una vez cerrado un periodo, nadie añade, contabiliza ni modifica asientos con esa
fecha o anteriores.

- `GET /contabilidad/bloqueo` → `{ fechaBloqueo, actualizadoEn }` (`fechaBloqueo: null` = sin bloqueo).
- `PUT /contabilidad/bloqueo` con `{ "fecha": "AAAA-MM-DD" }` cierra hasta esa fecha **inclusive**;
  con `{ "fecha": null }` reabre todos los periodos. Requiere `ContabilidadGestionar`.

La fecha de bloqueo (`FechaBloqueo`) vive en `ConfiguracionContabilidad` (clave = `empresa_id`). Todos
los casos de uso que asientan por una fecha elegida por el usuario la respetan vía `GuardaPeriodo`:
asiento manual, saldos iniciales, contabilización de documentos pendientes (`PosterDocumento`),
compras y bajas/enajenaciones de inmovilizado. Un asiento en periodo cerrado se rechaza con
409 `periodo.bloqueado`. La amortización periódica **salta** los meses ya bloqueados (se amortiza
cada mes antes de cerrarlo). **Excepción**: el cierre de ejercicio registra la regularización y el
cierre a 31/12 aunque ese periodo esté bloqueado. Reabrir periodos es una acción de administrador y
queda en el registro de auditoría.

## Punteo (conciliación de apuntes)

Cada apunte del mayor puede **puntearse** (marcarse como casado/verificado contra un extracto bancario
o documento externo), con una **referencia** opcional común que agrupa los apuntes casados entre sí. Es
una anotación de control: no altera importes ni la contabilidad, pero permite separar en el mayor lo
**punteado** de lo **pendiente** (base de la conciliación bancaria).

- `GET /contabilidad/mayor/{codigo}?ejercicio=` devuelve cada línea con su `apunteId`, `punteado` y
  `punteoReferencia`, además del saldo acumulado.
- `POST /contabilidad/puntear` con `{ "apunteIds": [...], "referencia": "EXT-07" }` puntea esos apuntes.
- `POST /contabilidad/despuntear` con `{ "apunteIds": [...] }` retira la marca.

El estado vive en cada `Apunte` (`Punteado`, `PunteoReferencia`, `PunteadoEn`). En la interfaz, la
cuenta se elige en «Libro mayor y punteo» y el saldo se descompone en *saldo*, *punteado* y *pendiente
de puntear*.

## Verificación de integridad

`GET /contabilidad/verificacion?ejercicio=` devuelve el diagnóstico que mira una auditoría antes de
fiarse de la contabilidad (`VerificacionIntegridadDto`):

- **Cuadre global**: suma de todo el debe frente a todo el haber del ejercicio (`totalDebe`,
  `totalHaber`, `cuadra`). Debe cumplirse siempre —cada asiento cuadra por construcción—, y el chequeo
  lo confirma sobre el total.
- **Numeración correlativa**: número de asientos, primer y último número, y los `huecosNumeracion`
  (números ausentes dentro del rango) y `numerosDuplicados` (no deberían existir: hay índice único
  `ux_asiento_empresa_ejercicio_numero`).

Se calcula con `GROUP BY` en la base de datos (cuadre) y la lista de números del ejercicio (numeración),
sin cargar los apuntes en memoria. En la interfaz es el panel «Verificación de integridad».

## Presupuesto y ejecución (presupuesto vs real)

La empresa puede fijar un **presupuesto anual por cuenta de gestión** (gastos del grupo 6 e ingresos del
grupo 7) y comparar lo previsto con lo contabilizado. Es el informe de gestión que mira gerencia.

- `GET /contabilidad/presupuesto?ejercicio=` → importe previsto por cuenta.
- `PUT /contabilidad/presupuesto` con `{ "ejercicio": 2026, "lineas": [{ "cuentaCodigo": "600", "importe": 20000 }] }`
  guarda el presupuesto (upsert; importe 0 elimina esa cuenta). Solo admite cuentas de los grupos 6 y 7
  (`presupuesto.cuenta_no_gestion` en otro caso). Requiere `ContabilidadGestionar`.
- `GET /contabilidad/presupuesto-vs-real?ejercicio=` → ejecución presupuestaria: por cada cuenta, el
  **presupuesto**, el **real** (grupo 6 por saldo deudor, grupo 7 por saldo acreedor), la **desviación**
  (real − presupuesto) y su **porcentaje**; con totales de gastos e ingresos y el **resultado
  presupuestado** frente al **resultado real**.

El presupuesto vive en la tabla `presupuesto_cuenta` (una fila por empresa, ejercicio y cuenta, con RLS y
unicidad `ux_presupuesto_empresa_ejercicio_cuenta`). El real se calcula agregando por cuenta con
`GROUP BY`. En la interfaz es el panel «Presupuesto vs real» (verde = desviación favorable, rojo =
desfavorable) con un editor por cuenta.

## Ratios financieros

`GET /contabilidad/ratios?ejercicio=` calcula los ratios del ejercicio desde las Cuentas Anuales
normalizadas (`RatiosFinancierosDto`). Cada ratio es `null` si su denominador es cero.

- **Liquidez**: liquidez (activo corriente / pasivo corriente), prueba ácida (sin existencias) y fondo
  de maniobra.
- **Solvencia y endeudamiento**: solvencia (activo / exigible), endeudamiento (exigible / patrimonio
  neto) y autonomía financiera (PN / exigible).
- **Rentabilidad**: económica (ROA = resultado / activo), financiera (ROE = resultado / PN), margen neto
  (resultado / ingresos) y rotación de activo (ingresos / activo).

En la interfaz, el panel «Ratios financieros» colorea cada valor según referencias orientativas (verde
holgado, ámbar ajustado, rojo tensión).

## Comparativa multi-ejercicio

`GET /contabilidad/comparativa?ejercicio=&anios=` devuelve, del ejercicio más antiguo al más reciente,
las cifras clave de cada año (`ComparativaMultiejercicioDto`): ingresos y gastos (grupos 7 y 6),
resultado, total activo y patrimonio neto. En la interfaz, el panel «Comparativa de ejercicios» muestra
los años en columnas con la variación del último frente al anterior (verde = mejora; en gastos, bajar
es mejora). `anios` admite de 1 a 6 (3 por defecto).

## Estados financieros: EFE y ECPN

Además del balance y la cuenta de PyG, las Cuentas Anuales incluyen los otros dos estados principales,
calculados desde los asientos del ejercicio (aproximación, a validar con la gestoría):

- **Estado de Flujos de Efectivo** (`GET /contabilidad/flujos-efectivo?ejercicio=`): variación de la
  tesorería (subgrupo 57) del ejercicio, clasificada por la contrapartida de cada movimiento en flujos
  de **explotación**, **inversión** (contrapartida en inmovilizado grupo 2 o inversiones financieras
  53/54) y **financiación** (grupo 1 o deudas financieras 50/51/52/55), con el efectivo al inicio (de
  los asientos de apertura) y al final. La regularización y el cierre se excluyen.
- **Estado de Cambios en el Patrimonio Neto** (`GET /contabilidad/cambios-patrimonio?ejercicio=`): parte
  del patrimonio neto de apertura, suma el resultado del ejercicio y recoge el resto de variaciones
  (aportaciones, distribución) hasta el patrimonio neto final (`EstadoCambiosPatrimonioDto`).

En la interfaz aparecen bajo el panel «Cuentas Anuales», tras el balance y la PyG.

## Informes contables y extracto de cuenta

El módulo cubre los informes contables habituales, todos acotados por ejercicio: **libro diario**
(`/contabilidad/diario`), **balance de sumas y saldos** (`/contabilidad/balance`), **libro mayor**
(`/contabilidad/mayor/{codigo}`), **Cuentas Anuales** (`/contabilidad/cuentas-anuales`), **Pérdidas y
Ganancias** (`/contabilidad/pyg`) y **balance de situación** (`/contabilidad/balance-situacion`).

`GET /contabilidad/extracto/{codigo}?ejercicio=&desde=&hasta=` es el **extracto de cuenta**: devuelve el
**saldo anterior** (arrastre de lo previo a `desde`), los movimientos del periodo con saldo acumulado, y
los totales (`ExtractoCuentaDto`). Sin `desde`/`hasta` cubre todo el ejercicio. En la interfaz es el
panel «Libro mayor y extracto», con punteo incluido.

**Exportación**: todas las tablas de la interfaz incorporan un botón «Exportar» que descarga a CSV
(abrible en Excel) las columnas y filas visibles, de modo que diario, sumas y saldos, mayor/extracto,
Cuentas Anuales, presupuesto, ratios y comparativa se exportan de forma homogénea. La exportación a PDF
de los libros (diario y mayor) con formato de legalización queda pendiente como mejora.

## Invariantes

- **Cuadre**: un asiento no se crea si la suma del debe ≠ la suma del haber, o si su importe es cero.
  La única excepción es la **entrada manual** cuando la empresa tiene activado *permitir descuadres*
  (ver abajo); los asientos **automáticos** (facturas, cierre, saldos iniciales) siempre cuadran.
- **Apunte válido**: cada apunte carga en el debe **o** abona en el haber (no ambos ni ninguno), con
  importes no negativos. Mínimo dos apuntes.
- **Inmutable**: un asiento no se edita una vez creado (las correcciones se hacen con otro asiento).
- **Ejercicio cerrado**: una vez generado el asiento de cierre, el ejercicio **no admite nuevos
  asientos** (409 `asiento.ejercicio_cerrado`), ni manuales ni de contabilización. La contabilidad de
  ese año queda congelada.

## Asientos manuales descuadrados (opcional)

Por defecto un asiento manual que no cuadra se rechaza (400 `asiento.descuadrado`). Algunas
instalaciones necesitan registrar un apunte provisional descuadrado (ajustes, migración de saldos
históricos, correcciones puntuales). Para ello la empresa puede **permitir descuadres** en la entrada
manual:

- `PUT /contabilidad/permitir-descuadres` con `{ "permitir": true }` activa la excepción y devuelve la
  configuración (`GET /contabilidad/config` incluye `permitirAsientosDescuadrados`).
- Solo afecta a `POST /contabilidad/asientos` (vía `CrearAsiento`). Los asientos generados por el
  sistema (contabilización de facturas, cierre, saldos iniciales) **siguen exigiendo cuadre**.
- Un asiento a importe cero (debe y haber a 0) se rechaza **aunque** se permitan descuadres: no aporta
  nada. El resto de invariantes (apunte válido, mínimo dos apuntes, cuentas numéricas) se mantienen.

El flag `PermitirAsientosDescuadrados` vive en `ConfiguracionContabilidad` (clave = `empresa_id`,
columna `permitir_asientos_descuadrados`, por defecto `false`).

## Raíces contables de tercero (configurables por empresa)

Por defecto las subcuentas de tercero cuelgan de las raíces del PGC: **430** clientes, **400**
proveedores, **410** acreedores, **465** trabajadores. Cada empresa puede personalizarlas (p. ej. usar
`4300` para clientes y numerar `43000001`, `43000002`…), con dos salvaguardas que mantienen la
contabilidad sana:

- **Dentro del grupo del PGC**: la raíz personalizada **debe empezar por la raíz estándar** (`430` →
  `4300`, `43000`…). Así toda subcuenta sigue agregándose bajo el mismo nodo del plan y los informes
  (balance de situación, cuentas anuales, PyG) no se ven afectados. Una raíz fuera de grupo se rechaza
  (400 `contabilidad.raiz_fuera_grupo`); también se validan el formato numérico
  (`contabilidad.raiz_invalida`) y la longitud máxima (`contabilidad.raiz_larga`,
  `LongitudRaizMaxima` = longitud de subcuenta − 1).
- **Solo en implantación**: una raíz **no puede cambiarse una vez existen subcuentas individuales** de
  ese tipo (409 `contabilidad.raiz_en_uso`), para no dejarlas huérfanas. Es una decisión a tomar antes
  de empezar a operar.

`PUT /contabilidad/raices-tercero` con `{ "clientes": "4300", "proveedores": null, ... }` (vacío o `null`
= estándar del PGC) y devuelve la configuración con las raíces **efectivas**. `GET /contabilidad/config`
incluye `raizClientes`, `raizProveedores`, `raizAcreedores` y `raizTrabajadores` (siempre resueltas al
valor efectivo). Las columnas `raiz_clientes`/`raiz_proveedores`/`raiz_acreedores`/`raiz_trabajadores`
en `config_contabilidad` guardan solo la personalización (`null` = PGC).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/contabilidad/cuentas` | `contabilidad.leer` | Plan de cuentas (se siembra si falta). |
| `GET` | `/contabilidad/diario?ejercicio=` | `contabilidad.leer` | Libro diario del ejercicio. |
| `GET` | `/contabilidad/mayor/{codigo}?ejercicio=` | `contabilidad.leer` | Libro mayor de una cuenta (con saldo acumulado). |
| `GET` | `/contabilidad/balance?ejercicio=` | `contabilidad.leer` | Balance de sumas y saldos. |
| `GET` | `/contabilidad/pyg?ejercicio=` | `contabilidad.leer` | Cuenta de Pérdidas y Ganancias (grupos 6 y 7). |
| `GET` | `/contabilidad/balance-situacion?ejercicio=` | `contabilidad.leer` | Balance de situación por masas patrimoniales. |
| `POST` | `/contabilidad/cierre?ejercicio=` | `contabilidad.gestionar` | Cierra el ejercicio (regularización + cierre + apertura). |
| `GET` | `/contabilidad/existencias?fecha=` | `contabilidad.leer` | Lo que saldría al regularizar existencias a esa fecha: cuentas, artículos, avisos e impedimento (A3c1). |
| `POST` | `/contabilidad/existencias` | `contabilidad.gestionar` | Regulariza: `{ fecha, ajustes: [{ cuenta, final }] }`. **201** |
| `GET` | `/contabilidad/existencias/regularizaciones` | `contabilidad.leer` | Las hechas, de la más reciente a la más antigua. |
| `GET` | `/contabilidad/existencias/regularizaciones/{id}` | `contabilidad.leer` | Una, con sus cuentas y artículos. |
| `POST` | `/contabilidad/existencias/regularizaciones/{id}/anular` | `contabilidad.gestionar` | Anula la última con su contrasiento. |
| `POST` | `/contabilidad/asientos` | `contabilidad.gestionar` | Crea un asiento manual. **201** |
| `GET` | `/contabilidad/modo` | `contabilidad.leer` | Modo de contabilidad actual. |
| `PUT` | `/contabilidad/modo` | `contabilidad.gestionar` | Cambia el modo (Simple / Completo). |
| `GET` | `/contabilidad/config` | `contabilidad.leer` | Modo, contabilización automática, longitud de subcuenta, descuadres y raíces de tercero. |
| `PUT` | `/contabilidad/contabilizacion-automatica` | `contabilidad.gestionar` | Activa/desactiva la contabilización automática. |
| `PUT` | `/contabilidad/permitir-descuadres` | `contabilidad.gestionar` | Permite/impide asientos manuales descuadrados. |
| `PUT` | `/contabilidad/raices-tercero` | `contabilidad.gestionar` | Personaliza las raíces contables de tercero (deben extender la raíz PGC). |
| `GET` | `/contabilidad/pendientes` | `contabilidad.leer` | Documentos pendientes de contabilizar (panel). |
| `PUT` | `/contabilidad/pendientes/{id}/fecha-registro` | `contabilidad.gestionar` | Cambia la fecha de registro de un pendiente. **204** |
| `PUT` | `/contabilidad/pendientes/{id}/cuenta` | `contabilidad.gestionar` | Fija o quita la cuenta de gasto/ingreso de un pendiente (T6c2b). **200** con el pendiente. |
| `GET` | `/contabilidad/pendientes/{id}/propuesta` | `contabilidad.leer` | El asiento que saldría al contabilizarlo ahora, con el porqué de cada cuenta y el impedimento, si lo hay (A3b). **409** si ya está contabilizado. |
| `GET` | `/contabilidad/cuentas-articulo` | `contabilidad.leer` | Cuentas para elegir las de un artículo o familia: grupos 2, 3, 6 y 7 del plan y las del PGC que se dan de alta al contabilizar (A3b). |
| `GET` | `/contabilidad/cuentas-gasto` | `contabilidad.leer` | Cuentas para elegir la cuenta de gasto: grupos 6 y 2 del plan y las del plan básico y el PGC que se dan de alta al contabilizar. |
| `POST` | `/contabilidad/pendientes/contabilizar` | `contabilidad.gestionar` | Contabiliza los pendientes indicados. **200** con `contabilizados` y `errores` (los que no se pudieron, con su motivo). |
| `GET` | `/contabilidad/reglas` | `contabilidad.leer` | Reglas de contabilización (cuenta por familia/tipo). |
| `POST` | `/contabilidad/reglas` | `contabilidad.gestionar` | Crea una regla. **201** |
| `PUT` | `/contabilidad/reglas/{id}` | `contabilidad.gestionar` | Actualiza una regla. |
| `DELETE` | `/contabilidad/reglas/{id}` | `contabilidad.gestionar` | Elimina una regla. **204** |

## Plan de cuentas

Se siembra por empresa un subconjunto común del PGC (129 Resultado del ejercicio, 400, 430, 472, 477,
4771, 475, 4751, 570, 572, 600, 621–629, 700, 705…) la primera vez que se consulta el plan o se genera un
asiento. Es ampliable (los asientos referencian cuentas por su código; el plan da el nombre para los
informes).

## Persistencia

- Esquema **`contabilidad`**: `cuenta`, `asiento` (con `apunte` como colección propia),
  `config_contabilidad`, `documento_pendiente` y `regla_contabilizacion`.
- RLS por empresa en `cuenta`, `asiento`, `config_contabilidad`, `documento_pendiente` y
  `regla_contabilizacion`; el `apunte` se protege a través de su `asiento` (filtro global de EF Core).
- Índices: únicos `(empresa_id, codigo)` en cuenta y `(empresa_id, ejercicio, numero)` en asiento;
  `(empresa_id, estado)` en `documento_pendiente`; `(empresa_id, sentido)` en `regla_contabilizacion`.
- `config_contabilidad` incorpora las columnas `contabilizacion_automatica` (por defecto `false`) y
  `longitud_subcuenta` (por defecto 8).
- `cuenta` incorpora `tercero_id`/`tipo_tercero` (subcuentas de tercero) con índice `(empresa_id, tercero_id)`.
- Además existen las tablas del inmovilizado (`inmovilizado`, `dotacion_amortizacion`,
  `ajuste_fiscal_amortizacion`); ver [`inmovilizado.md`](inmovilizado.md).
- Migraciones: `MigracionInicialContabilidad`, `ContabilizacionDiferida` (tabla `documento_pendiente`
  + columna `contabilizacion_automatica` + RLS), `ReglasContabilizacion` (tabla
  `regla_contabilizacion` + RLS), `Inmovilizado` (tablas del inmovilizado + RLS) y
  `SubcuentasTerceros` (columnas `tercero_id`/`tipo_tercero` en `cuenta` y `longitud_subcuenta`).
- `RecargoYErrorEnPendientes`: columnas `cuota_recargo` y `ultimo_error` en `documento_pendiente`.
  Repara las ventas pendientes que ya tenían recargo: lo recupera como
  `total − (base + IVA − retención)`, para que se puedan contabilizar.
- `RepartoPorLineas` (A3b): columnas `lineas` (jsonb), `cuota_igic` y `cuenta_manual` en
  `documento_pendiente`. Los pendientes que ya tenían cuenta la conservan como fijada.
- `RegularizacionExistencias` (A3c1): tabla `regularizacion_existencias` + RLS, con sus líneas por cuenta y sus artículos en
  jsonb y los ids de su asiento y del de anulación.

## Composición

- Recepción define el puerto `IContabilizador`; Contabilidad lo implementa con `ContabilizadorSegunModo`
  (registrado **después** de Recepción para sustituir el adaptador por defecto). Hoy solo registra el
  gasto; el asiento llega por la cola.
- `AlxorCore.Nucleo` define el puerto `IColaContabilizacion`; Contabilidad lo implementa con
  `EncolarDocumento`. Facturación, Gastos, Recepción y Compras **encolan** sus documentos sin conocer
  este módulo. El asiento se genera al contabilizar desde el panel (o al encolar si la contabilización
  automática está activa). `EncolarDocumento` es **idempotente** por documento de origen (no duplica el
  pendiente aunque el mensaje se reintente).
- **Bandeja de salida (outbox transaccional)**: al emitir una factura o un ticket, o al registrar un
  gasto, el documento a contabilizar se guarda como `mensaje_salida` en la **misma transacción** que el
  documento de origen (cada módulo tiene su propia tabla `mensaje_salida` en su esquema), de modo que
  emitir/registrar y encolar su contabilización son **atómicos**. Un despachador procesa los mensajes
  pendientes tras confirmar la operación y en cada operación posterior (reintento «al menos una vez»),
  por lo que ningún documento queda sin su contabilización aunque el destino falle en ese instante; el
  consumo es idempotente. El ciclo de venta (pedido → factura) hereda el outbox al facturar vía
  `EmitirFactura`. La serialización de la carga se comparte en `AlxorCore.Nucleo` (`SalidaJson`). Mejora
  futura: un despachador en segundo plano para recuperar mensajes atascados sin esperar a la siguiente
  operación.

## Tests

- **Unitarios**: cuadre del asiento (cuadrado/descuadrado, apunte debe-y-haber, mínimo de apuntes),
  validación del código de cuenta, el `documento_pendiente` (fecha de registro editable solo mientras
  está pendiente; no se recontabiliza) y la resolución de reglas (regla válida, cuenta genérica sin
  reglas, gana la más específica, ventas y compras no se mezclan).
- **Integración**: modo por defecto Simple; alta de asiento manual y su aparición en el diario;
  asiento descuadrado → 400; una compra queda **pendiente** sin asiento por defecto; el contable ajusta
  la fecha de registro y contabiliza desde el panel (asiento 629/472 al debe, 400 al haber); con
  contabilización automática se asienta al instante; una **venta** genera el asiento de ingreso
  (430 al debe; 705/477 al haber); y en modo Simple no se crean pendientes. Cierre: la **PyG** resta
  gastos a ingresos; el **balance de situación** cuadra incluyendo el resultado en el patrimonio neto;
  el **cierre** genera regularización + cierre en el ejercicio y apertura en el siguiente; y no se puede
  cerrar dos veces ni asentar en un ejercicio ya cerrado.
- **Cuenta de gasto del proveedor (T6c2b)**: unitarios `CuentaResultadoTests` (22: la cuenta del pendiente,
  cambiarla o quitarla, mal escrita, ya contabilizado, `CuentaOPadre`, `Admite` y el catálogo del PGC);
  integración `CuentaGastoAsientoTests` (8: gasto en la cuenta del proveedor con alta de 625 y de la
  subcuenta de 629, sin cuenta manda la regla, contabilización automática, las condiciones solo admiten
  cuentas posibles, el contable la cambia o la quita, albarán de compra en la cuenta del proveedor, y gasto
  aprobado después).

## Subcuentas de tercero (código contable siguiente)

Clientes, proveedores y trabajadores pueden tener su **subcuenta contable individual**, autonumerada
(el «código siguiente») a partir de su cuenta raíz:

- Clientes → raíz **430**, proveedores → **400**, trabajadores → **465**.
- La **longitud** de la subcuenta es configurable por empresa (`PUT /contabilidad/longitud-subcuenta`,
  por defecto **8** dígitos, estándar ContaPlus/a3). Con longitud 8 y raíz 430, el primer cliente es
  `43000001`, el siguiente `43000002`, etc.

El comportamiento depende del **modo de contabilidad**:

- **Simple**: los terceros **comparten la cuenta raíz** (430/400/465); no hay subcuentas individuales.
- **Completo**: cada tercero tiene su **subcuenta propia**. Se sugiere el código siguiente, pero es
  **editable** y no tiene por qué empezar por la raíz (puedes teclear cualquier cuenta).

La subcuenta se registra como una **`Cuenta` del plan** etiquetada con el `tercero_id` (columnas
`tercero_id`/`tipo_tercero`), de modo que aparece en el libro mayor y el balance con el saldo de ese
tercero. Al **contabilizar** una venta o una compra, el asiento usa la subcuenta del tercero si la
tiene asignada; si no, la cuenta raíz genérica.

- **Una subcuenta, un tercero**: pedir para un tercero una subcuenta que ya es de otro devuelve `409`
  `subcuenta.de_otro_tercero` («La subcuenta 43000001 ya es de otro tercero (Bar La Plaza)…») y no cambia
  nada. Antes se la quitaba al otro sin avisar.
- Cambiar la subcuenta de un tercero suelta la anterior, que se queda en el plan con sus apuntes.
- **En la ficha** (React) de cliente, proveedor o acreedor: pestaña Fiscal → sección Contabilidad (ver
  [terceros](terceros.md#ficha-completa-subcuenta-campos-personalizados-y-obligatorios-t5c)). Los acreedores
  usan el tipo `Acreedor` (raíz 410).

### API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/contabilidad/subcuenta-siguiente?tipo=Cliente\|Proveedor\|Acreedor\|Trabajador` | `contabilidad.leer` | Sugiere el código siguiente (o la raíz en modo Simple). |
| `GET` | `/contabilidad/subcuenta?tipo=&terceroId=` | `contabilidad.leer` | Subcuenta asignada a un tercero. |
| `GET` | `/contabilidad/subcuentas?tipo=` | `contabilidad.leer` | Subcuentas asignadas de un tipo (para los listados). |
| `PUT` | `/contabilidad/subcuenta` | `contabilidad.gestionar` | Asigna/edita la subcuenta de un tercero (autonumerada o manual). `409 subcuenta.de_otro_tercero` si es de otro. |
| `PUT` | `/contabilidad/longitud-subcuenta` | `contabilidad.gestionar` | Cambia la longitud de subcuenta de la empresa. |

## Cuentas Anuales y modelo 200 (Impuesto de Sociedades)

A partir de los mismos saldos contables se generan (aproximación PGC-Pymes abreviado, mejor esfuerzo a
validar con la gestoría):

- **Cuentas Anuales** (`GET /contabilidad/cuentas-anuales?ejercicio=`): balance de situación
  normalizado por masas y epígrafes (activo no corriente/corriente; patrimonio neto, pasivo no
  corriente/corriente) y cuenta de PyG normalizada con subtotales (resultado de explotación,
  financiero, antes de impuestos y del ejercicio). El balance cuadra por construcción.
- **Modelo 200 / liquidación del IS** (`GET /contabilidad/modelo-200?ejercicio=&tipo=&ajustesAumentos=&ajustesDisminuciones=&deducciones=&retenciones=`):
  resultado contable antes de impuestos (ingresos del grupo 7 − gastos del grupo 6 salvo el 630),
  base imponible (± ajustes extracontables), cuota íntegra al tipo indicado (25 % por defecto), cuota
  líquida (− deducciones) y cuota diferencial (− retenciones y pagos a cuenta; las retenciones se
  toman del saldo deudor de la 473 si no se indican). No es el modelo 200 oficial completo con todas
  sus casillas: es la liquidación calculada desde la contabilidad.

## Inmovilizado y amortizaciones

La amortización del inmovilizado (contable y fiscal, impuesto diferido, baja y enajenación) es un
submódulo de Contabilidad con su propia documentación: ver [`inmovilizado.md`](inmovilizado.md).

## Rendimiento

Los informes contables (balance de sumas y saldos, libro mayor agregado, PyG, balance de situación,
cuentas anuales y modelo 200) calculan los saldos **agregando por cuenta con `GROUP BY` en la base
de datos** (`SaldosAgregadosAsync`), en lugar de cargar todos los apuntes del ejercicio en memoria.
El consumo de memoria queda acotado por el **número de cuentas**, no por el volumen de asientos, de
modo que el coste no crece con el tamaño de la contabilidad. Del mismo modo, el control de ejercicio
cerrado usa un `EXISTS` (`TieneCierreAsync`) en lugar de traer los asientos de cierre.

## Futuro (documentado)

Modelo oficial de PyG y balance con todos los epígrafes normalizados del PGC (activo/pasivo/PN
abreviado y normal).

## Contabilización de tesorería (TS2)

Con **«Contabilizar tesorería»** (`ConfiguracionContabilidad.ContabilizarTesoreria`; solo en modo Completo), los cobros, los pagos, los traspasos, los movimientos directos y los cierres de caja mandan su asiento hecho
(`SentidoContable.Tesoreria`, con `Apuntes`): Contabilidad solo cambia la 430 o la 400 por la subcuenta del tercero, da de alta las que falten del plan oficial y junta las líneas iguales. Viene activado en las empresas
nuevas y desactivado en las que ya existían. Qué lleva cada uno, en `tesoreria.md`.

## Contabilización de albaranes de venta (devengo anticipado · opcional)

Por defecto solo la **factura** genera asiento (Debe 430 cliente / Haber 705 ingreso + 477 IVA). Para
la **facturación en diferido** (se entrega a lo largo del mes y se factura al final), la empresa puede
activar **«Contabilizar albaranes»** (`ConfiguracionContabilidad.ContabilizarAlbaranes`, en el panel de
Contabilidad; solo en modo Completo). Con el ajuste activo:

- Al emitir un **albarán de venta** se reconoce la venta por anticipado: **Debe 4309** «Clientes,
  facturas pendientes de formalizar» / **Haber 705** ingreso, por la **base** de lo entregado (valorada
  con los precios del pedido), **sin IVA**. La cuenta 4309 se añade al plan básico.
- La **factura** posterior **regulariza**: **Debe 430** (total) / **Haber 4309** (base ya reconocida en
  albaranes) + **Haber 705** (base restante, si la hay) + **Haber 477** (IVA). Así el **ingreso se
  reconoce una sola vez** (en el albarán) y el **IVA se devenga en la factura**; 4309 queda saldado.

La base ya reconocida la calcula Facturación como lo **servido** del pedido (`CantidadServida ×
precio`) y viaja a Contabilidad en la `BaseReconocida` de cada línea. El *gating* vive
en la contabilización (`EncolarDocumento`): si el ajuste está **desactivado**, el albarán no genera
asiento y la factura contabiliza el ingreso clásico (sin tocar 4309), ignorando ese importe. La
idempotencia del *outbox* es por `(empresa, origen, id)`; «AlbaranVenta» y «FacturaVenta» son orígenes
distintos. Respeta el bloqueo de periodo (un asiento en periodo cerrado queda **pendiente**).
La `4309` se salda por lo que se reconoció en los albaranes; si la factura lleva un descuento que el
albarán no tenía, la diferencia baja del ingreso (antes quedaba un resto en la `4309`).

**Compra (espejo):** el mismo ajuste gobierna el **albarán de compra**. Al recibir mercancía se asienta
**Debe 6xx compra / Haber 4009** «Proveedores, facturas pendientes de recibir» (base recibida, sin IVA);
la **factura de compra** regulariza **Debe 4009** (base recibida) **+ Debe 472** (IVA) / **Haber 400**
(total), sin duplicar el gasto. La base recibida la calcula Compras como `CantidadRecibida × precio` del
pedido y viaja por un **outbox propio del módulo Compras** (espejo del de Facturación/Gastos): el albarán
y su mensaje de contabilización se guardan en la misma transacción, y la base recibida llega a la factura
a través de `DatosContabilizacion → RegistrarGastoComando → DocumentoContabilizable.Lineas`
(el gasto de la factura de compra se auto-contabiliza, nunca pasa por aprobación). Cuenta 4009 añadida al plan.
