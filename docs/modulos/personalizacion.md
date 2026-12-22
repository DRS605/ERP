# Campos personalizados (personalización por cliente)

Módulo que permite a **cada empresa añadir sus propios campos** a las entidades del ERP (clientes,
artículos, proveedores, facturas, gastos…) **sin tocar código ni la base de datos**. Es la respuesta
a la pregunta «seguro que algún cliente pide un desarrollo»: la mayoría de esas peticiones se resuelven
con una simple configuración, no con un fork del programa.

La regla de oro del producto: **un solo código base para todos**. Las personalizaciones viven como
*datos* (definiciones + valores), nunca como ramas de código por cliente.

## Concepto

Dos piezas:

1. **Definición de campo** (`CampoPersonalizado`): qué campo, de qué tipo, sobre qué entidad. P. ej.
   «Nº de socio» (texto) en los clientes, «Variedad» (lista) en los artículos.
2. **Valor** (`ValorCampoPersonalizado`): el valor de ese campo para una instancia concreta (el
   «Nº de socio» = «1234» del cliente X). Todo se guarda como texto y se interpreta según el tipo.

Los valores viven en un módulo central, indexados por `(entidad, entidadId)`, de modo que **ningún
módulo de negocio** (Terceros, Catálogo, Facturación…) necesita conocer el mecanismo ni cambiar su
esquema. La capa de API compone la ficha con sus campos personalizados al vuelo.

## Entidades admitidas

`cliente`, `proveedor`, `articulo`, `factura`, `gasto` (catálogo `EntidadesPersonalizables`). Añadir
una entidad al catálogo la habilita en todo el mecanismo.

## Tipos de campo

`Texto`, `TextoLargo`, `Numero`, `Fecha`, `Booleano`, `Lista` (con opciones). Al guardar un valor se
**valida según el tipo** (un número debe ser número, una fecha una fecha, una opción de lista debe
estar entre las permitidas) y los campos **obligatorios** no pueden quedar vacíos.

La **clave** del campo es un identificador estable (slug) derivado del nombre (p. ej. «Nº de socio» →
`n_de_socio`), único por empresa y entidad. El slug se genera sin depender de normalización Unicode,
porque el ERP corre con `InvariantGlobalization` (se pliega á→a, ñ→n… con una tabla propia).

## Endpoints

Bajo `/personalizacion`, autenticados y multiempresa.

| Método | Ruta | Permiso | Qué hace |
| --- | --- | --- | --- |
| `GET` | `/personalizacion/entidades` | autenticado | Entidades que admiten campos. |
| `GET` | `/personalizacion/campos?entidad=&soloActivos=` | autenticado | Definiciones de campos. |
| `POST` | `/personalizacion/campos` | `empresa.ajustes` | Crea un campo. |
| `PUT` | `/personalizacion/campos/{id}` | `empresa.ajustes` | Edita un campo. |
| `POST` | `/personalizacion/campos/{id}/estado` | `empresa.ajustes` | Activa/desactiva (conserva valores). |
| `DELETE` | `/personalizacion/campos/{id}` | `empresa.ajustes` | Borra el campo y sus valores. |
| `GET` | `/personalizacion/valores/{entidad}/{entidadId}` | autenticado | Campos activos + valores de una instancia. |
| `PUT` | `/personalizacion/valores/{entidad}/{entidadId}` | autenticado | Guarda los valores (clave → valor). |

Un campo **desactivado** deja de pedirse en las fichas pero **conserva** los valores ya guardados.

## Interfaz

- **Ajustes → «Campos personalizados»**: definir, editar, activar/desactivar y borrar campos por
  entidad (quien tenga permiso de ajustes de la empresa).
- **Fichas de cliente, artículo y proveedor**: aparece una sección «Campos personalizados» con los
  campos activos de esa entidad, que se guardan junto a la ficha. En las fichas React de cliente y
  proveedor/acreedor van en la pestaña **Datos adicionales**, que solo aparece si la empresa tiene campos
  activos para esa entidad. El obligatorio vacío o el número mal escrito no deja guardar y lleva a esa
  pestaña; en un alta se guardan cuando el tercero ya tiene id.
- **Factura y gasto**: los campos se rellenan al crear el documento. En la **factura** se muestran
  además en su detalle (solo lectura), ya que la factura, una vez emitida, es inmutable.

## Persistencia

Esquema `personalizacion`:

- `campo_personalizado` (definiciones) — único por `(empresa_id, entidad, clave)`.
- `valor_campo_personalizado` (valores) — único por `(empresa_id, campo_id, entidad_id)`, con índice
  por `(empresa_id, entidad_id)` para componer la ficha.

Migración `MigracionInicialPersonalizacion`.

## Entidades admitidas

El motor se aplica a: **clientes, proveedores, sujetos, artículos, familias, facturas y gastos**.
Añadir una entidad nueva es registrarla en `EntidadesPersonalizables` y montar su ficha con la carga y
el guardado de valores (`cpCargar`/`cpGuardar` en la UI).

## Campos de serie obligatorios por instalación

Además de añadir campos nuevos, cada empresa puede exigir **campos que ya trae la ficha de fábrica**
(el NIF del cliente, el código de la familia…) sin tocar el modelo. Es un *overlay* por empresa: solo
se guardan las desviaciones (un campo marcado obligatorio); lo que no tiene regla sigue opcional.

- **Catálogo** (en código, `CamposEstandarCatalogo`): los campos de serie que cada entidad permite
  exigir. No incluye los que ya son obligatorios de fábrica (el nombre, el IVA del artículo…). De
  serie: cliente/proveedor (NIF, email, tipo, forma de pago, IBAN), sujeto (identificador), artículo
  (código/EAN, familia, proveedor habitual, código de barras) y familia (código, IVA por
  defecto, proveedor habitual, margen objetivo y prefijo del código).
- **Validación en servidor**: los endpoints de alta/edición de cada maestra consultan
  `ValidarCamposEstandar` antes de guardar; si falta un obligatorio, devuelven `400` con
  `campo_estandar.obligatorio` y **no** se persiste nada. La obligatoriedad de los campos *nuevos* se
  valida, como siempre, al guardar sus valores.
- **Interfaz**: *Ajustes → Personalización → «Campos de serie obligatorios»* (una casilla por campo y
  entidad). En la ficha, el campo exigido muestra un asterisco rojo y pierde el «(opcional)». En las
  fichas React de cliente y proveedor, además, falta uno y la ficha lleva a su pestaña sin llamar a la
  API: NIF y tipo en Datos, email en Contacto, forma de pago en Comercial o Compra y pago, IBAN en Bancos
  (una cuenta predeterminada para cobros o pagos).

### API

- `GET /personalizacion/estandar?entidad=<e>` — campos de serie de la entidad con su obligatoriedad.
- `PUT /personalizacion/estandar` — `{ entidad, clave, obligatorio }` (permiso de ajustes de empresa).

## Persistencia (añadido)

- `regla_campo_estandar` — overlay de obligatoriedad, único por `(empresa_id, entidad, clave)`, con RLS
  por empresa. Migración `CamposEstandarObligatorios`.
