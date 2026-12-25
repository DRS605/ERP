# Módulo Divisas (multidivisa)

Soporte de **multidivisa** para empresas que operan fuera de la zona euro. La **moneda funcional**
del ERP es el **euro (EUR)**: la contabilidad, el IVA y VeriFactu van siempre en euros. Este módulo
aporta la base para trabajar con divisas extranjeras: catálogo de divisas, **tipos de cambio**,
**conversión** a euros y cálculo de **diferencias de cambio**.

## Catálogo de divisas

`DivisasConocidas` (en el núcleo, `Nucleo/Comun/Divisas.cs`) es el catálogo de las divisas admitidas:
las que publica el Banco Central Europeo y las de otros países a los que se vende desde España (norte
de África, Golfo, Hispanoamérica), cada una con su código ISO 4217, su nombre y sus decimales.
`GET /divisas` lo expone. El euro es la moneda funcional y no admite tipo de cambio.

## Tipos de cambio

`TipoCambio` { Divisa (ISO, nunca EUR), Fecha, **TasaEur**, Origen } por empresa (RLS). La tasa es
**cuántos euros vale una unidad** (1 USD = 0,92 €) y se lee también al revés, `PorEuro`, **cuántas
unidades se dan por un euro** (1 € = 1,085 USD), que es como lo publica el Banco Central Europeo. Se
puede poner de las dos maneras; se guarda con catorce decimales para que lo escrito por un euro se
vuelva a leer igual, también en divisas que valen muy poco.

La **tasa vigente** a una fecha es la del registro más reciente con fecha ≤ la buscada. Registrar la
misma divisa y fecha actualiza la tasa (no duplica; hay índice único `empresa+divisa+fecha`).
Validaciones: divisa del catálogo, distinta de EUR, tasa mayor que cero. Si el cambio nuevo se mueve más
de una cuarta parte, o se parece más al último **puesto al revés** que al último (0,92 dólares por euro
cuando ayer eran 1,08), se guarda y se avisa.

Un cambio mal puesto se corrige o se quita: los documentos guardan el suyo y no cambian.

### Del Banco Central Europeo

«Importar del Banco Central Europeo» lee los tipos de referencia de los **últimos noventa días** (un XML
público, sin clave; no se le manda ningún dato de la empresa) y guarda los que falten. Los puestos a
mano (`Origen = Manual`) no se tocan. Se pulsa cuando hace falta: no se conecta solo. El Banco Central
Europeo no publica todas las del catálogo (dírham marroquí, dinar argelino, peso argentino…): esas se
ponen a mano. La dirección se puede cambiar con `Divisas:UrlBce` en la configuración. Si el servidor no
tiene salida a Internet, responde **409** `divisa.bce_no_responde` y se dice qué mirar.

### Pantalla

Maestros › Cobros y pagos › **Divisas**: cada divisa con su último cambio, por un euro y por una unidad,
de qué día es y de dónde sale. Al abrir una se ven todos los suyos, con «Cambiar» y «Quitar». Los mira
cualquiera; ponerlos y traerlos pide el permiso `empresa.ajustes`.

## Conversión

`GET /divisas/convertir?divisa=&importe=&fecha=` convierte un importe en divisa a euros con la tasa
vigente a la fecha (`importe × tasa`, redondeo a 2 decimales). El euro se convierte a sí mismo (tasa
1). Si no hay tipo de cambio para esa divisa y fecha, devuelve **404**. El puerto transversal
`IConversorDivisa` (en el núcleo) da a los demás módulos el cambio de un día, con la fecha de la que es
(`CambioVigenteAsync`), sin acoplarse a la persistencia de Divisas. Lo usan las tarifas, los precios de
compra, el **pedido de compra** y los **documentos de venta** (ver «En la moneda del cliente» en `ventas.md`).

## Diferencias de cambio

`CalculadoraDivisa.Diferencia` calcula la diferencia de cambio en euros de una posición en divisa
entre dos tasas. Para un **activo** (saldo a cobrar) el resultado es `valorNuevo − valorOrigen`; para
un **pasivo** (a pagar) es el inverso (si la divisa se aprecia, se debe más y hay pérdida). Un
resultado **positivo** es un ingreso financiero (cuenta **768**) y uno **negativo**, un gasto (**668**).

`POST /divisas/diferencias-cambio` recibe la fecha de valoración y una lista de posiciones abiertas
(referencia, divisa, importe en divisa, tasa de origen, si es activo o pasivo), busca la tasa vigente
a la fecha de valoración y devuelve, por posición, la diferencia y su cuenta (668/768), con el total
de ingresos, gastos y neto. Es la base de la **revalorización de saldos en divisa** al cierre del
ejercicio.

La diferencia **al cobrar** o **al pagar** una factura en otra moneda la calcula Tesorería con lo que ha entrado o salido del banco (ver «Cobros
en otra moneda» en `tesoreria.md`).

## API

| Método | Ruta | Auth | Descripción |
|---|---|---|---|
| `GET` | `/divisas` | JWT | Catálogo de divisas admitidas. |
| `GET` | `/divisas/cambios` | JWT + empresa | Las divisas con el último tipo de cambio de cada una. |
| `GET` | `/divisas/{codigo}/cambio?fecha=` | JWT + empresa | El vigente un día (hoy) y de qué día es. **404** si no hay. |
| `GET` | `/tipos-cambio?divisa=&limite=` | JWT + empresa | Los tipos de cambio, el más reciente primero. |
| `POST` | `/tipos-cambio` | permiso `empresa.ajustes` | Registra o actualiza uno: `TasaEur` o `PorEuro`. **201** |
| `POST` | `/tipos-cambio/bce` | permiso `empresa.ajustes` | Trae los de los últimos noventa días del Banco Central Europeo. |
| `DELETE` | `/tipos-cambio/{id}` | permiso `empresa.ajustes` | Quita uno mal puesto. |
| `GET` | `/divisas/convertir` | permiso `contabilidad.leer` | Convierte un importe en divisa a euros a una fecha. |
| `POST` | `/divisas/diferencias-cambio` | permiso `informe.leer` | Diferencias de cambio de posiciones abiertas. |

## Persistencia

Esquema **`divisas`**, tabla `tipo_cambio` (RLS por empresa; índice único `empresa+divisa+fecha`).

## Alcance y siguiente paso

El presupuesto, el pedido, el albarán y la factura de venta ya van en la moneda del cliente (V2d2b), con
su importe en ella y su contravalor en euros al cambio del documento, y se cobran en ella con su diferencia de
cambio (V2d2c). Lo que se declara y se contabiliza va en euros. El **pedido de compra** va en la moneda del proveedor
(C1, ver [Compras](compras.md#el-pedido-completo-c1)), y su factura y su pago, también (C4). Falta la **revalorización de saldos** al cierre del ejercicio.

## Tests

- **Unitarios**: ida y vuelta entre euros por unidad y unidades por euro; lectura del fichero del Banco
  Central Europeo; los que se traen no pisan los puestos a mano; aviso de cambio al revés; conversión a/desde euros; diferencias de cambio (activo que se aprecia → 768, que se
  deprecia → 668, y pasivo como inverso); validación de `TipoCambio` (código normalizado, EUR
  rechazado, divisa desconocida y tasa no positiva); catálogo.
- **Integración**: catálogo; alta/actualización de tipos de cambio y uso de la **tasa vigente** en la
  conversión según la fecha; el euro se convierte a sí mismo; conversión sin tasa da 404; reparto de
  diferencias en 768/668 (activo y pasivo).
