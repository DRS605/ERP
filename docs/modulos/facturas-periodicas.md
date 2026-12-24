# Facturas periódicas

Lo que se le factura a un cliente cada cierto tiempo (un mantenimiento, un alquiler, una venta a plazos) se escribe una vez y el sistema hace la factura cuando toca. Están en **Ventas › Facturación
periódica** (`/facturas-recurrentes`). La periódica no es una factura: es de donde salen. Cada una de las que salen es una factura normal, con su número, su registro fiscal y sus vencimientos.

## Qué se dice en ella

| Pestaña | Qué lleva |
|---|---|
| Qué se factura | Cliente, nombre, cada cuánto, primera factura, periodo que se factura, artículos y conceptos con su IVA y descuento, conceptos adicionales |
| Calendario y precios | Cuándo acaba, las próximas facturas con su fecha, periodo e importe, y la revisión de los precios |
| Emisión y cobro | Si sale sola o a mano, quién responde de ella, forma de pago, comercial, serie, moneda, almacén, centro, transportista y envío |
| Envío | Si se le manda por correo al emitirla, a qué direcciones y con qué mensaje |
| Referencia y notas | Su referencia, observaciones (se imprimen) y notas internas |
| Facturas e historial | Las que han salido, las que se quedaron sin facturar y los cambios de precio, de estado y saltos |

Al elegir el cliente trae lo suyo (forma de pago, comercial, moneda, IVA, IRPF, cargos), como en una factura.

### Cada cuánto y hasta cuándo

Cada semana, mes, dos meses, trimestre, cuatro meses, semestre o año. El día se repite: una del 31 sale el 28 de febrero y vuelve al 31 en marzo. Acaba en una fecha, después de un número de facturas, o no
acaba.

### Qué periodo se factura

| | Una mensual que toca el 5 de marzo |
|---|---|
| El periodo en curso | Del 1 al 31 de marzo |
| El anterior | Del 1 al 28 de febrero |
| Desde su fecha | Del 5 de marzo al 4 de abril |
| Hasta su fecha | Del 5 de febrero al 4 de marzo |
| Ninguno | La factura no lo dice |

El periodo se imprime en la factura, en el idioma del cliente, y va en la factura electrónica (`InvoicingPeriod`). A una **factura normal** también se le puede poner, en «Periodo y notas».

### Textos que cambian solos

En la descripción de una línea y en las observaciones se puede escribir `{periodo}`, `{mes}`, `{año}`, `{desde}`, `{hasta}`, `{n}` y `{total}`: «Mantenimiento de {mes} de {año}» sale como «Mantenimiento de enero de
2027», y «Cuota {n} de {total}», como «Cuota 3 de 12». Los meses van en el idioma del cliente. Una marca que no existe, o que pide un periodo o un total que no se ha dicho, no se admite.

### Precios

- **Fijos**: los que se escriben.
- **Los del día**: los que le toquen al cliente cuando se emita cada una, con su tarifa. Solo con artículo.

Los fijos se pueden **revisar cada año**: se dice cuándo y en qué tanto por ciento, y la primera factura desde esa fecha ya sale con los nuevos. Sin tanto por ciento, se avisa cuando toca y se decide entonces. También se
revisan a mano, una o varias a la vez, desde la lista. Queda apuntado cuándo cambió cada una y cuánto. Los cargos y los precios del día no se tocan.

## Cómo salen

El servicio `ServicioFacturacionRecurrente` mira **cada hora** las de todas las empresas (sección `FacturacionRecurrente`: `Activo`, `RetardoInicial`, `Intervalo`). La lista tiene además **Emitir las pendientes**, y la ficha,
**Emitir la del…**, que también sirve para adelantar la siguiente.

- La factura lleva la fecha del día en que sale. Su periodo es el de la fecha en que tocaba.
- Emitirla y apuntar que ya ha salido es **una sola cosa**: o las dos, o ninguna. Dos personas a la vez no la emiten dos veces.
- **Una por pasada.** Si el sistema ha estado parado y tocaban varias, sale la última y las anteriores quedan como **sin facturar**: en la ficha se facturan o se descartan una a una. Ninguna se pierde sin decirlo.
- **En pausa** no sale nada, y al reanudarla sigue por la siguiente que toque. **Omitir la próxima** deja esa fecha sin factura, sin gastar un número de cuota.
- Las que son **manual** no salen solas: se avisa a quien responde de ella de que toca.
- **Si no puede salir** (cliente bloqueado, periodo cerrado, sobre su límite de riesgo, forma de pago de baja…) se queda como estaba, dice por qué en la lista y en la ficha, y se avisa a quien responde de ella. Se vuelve a intentar.
- No pasan por aprobación: se aprueba al darlas de alta quien puede facturar.
- Si se manda por correo y el correo falla, la factura vale igual, y se avisa.

Una nueva se comprueba entera antes de guardarla: si su primera factura no podría salir, se dice. Al cambiarla solo se avisa. Con facturas ya emitidas no se cambia de cliente ni se borra: se pausa, o se copia para otro.

## API

| Método | Ruta | Permiso | Qué hace |
|---|---|---|---|
| `GET` | `/facturas-recurrentes` | `factura.leer` | Lista, con su estado, lo que supone al mes y lo que hay que hacer |
| `GET` | `/facturas-recurrentes/nueva?clienteId=` | `factura.emitir` | Lo que se propone para un cliente |
| `GET` | `/facturas-recurrentes/{id}` | `factura.leer` | Entera, con sus facturas y su historial |
| `POST` | `/facturas-recurrentes` | `factura.emitir` | La crea. **201** |
| `PUT` | `/facturas-recurrentes/{id}` | `factura.emitir` | La cambia |
| `DELETE` | `/facturas-recurrentes/{id}` | `factura.emitir` | La borra, si no ha emitido ninguna |
| `POST` | `/facturas-recurrentes/prever?id=` | `factura.emitir` | Cómo sale la próxima y el calendario, sin guardar nada |
| `POST` | `/facturas-recurrentes/{id}/estado` | `factura.emitir` | `{ activa }`: la pausa o la reanuda |
| `POST` | `/facturas-recurrentes/{id}/emitir` | `factura.emitir` | Emite la que toca, o con `{ numero }` una de las que quedaron sin facturar |
| `POST` | `/facturas-recurrentes/{id}/saltar` | `factura.emitir` | Pasa a la siguiente fecha |
| `POST` | `/facturas-recurrentes/{id}/descartar` | `factura.emitir` | `{ numeros }`: no se facturarán. Sin decir cuáles, todas las pendientes |
| `POST` | `/facturas-recurrentes/revisar` | `factura.emitir` | `{ porcentaje, proxima?, ids }`: cambia sus precios fijos |
| `POST` | `/facturas-recurrentes/procesar` | `factura.emitir` | Emite las que tocan, o solo las de `{ ids }`. Dice las que no han podido salir y por qué |

Errores: `recurrente.no_encontrada`, `sin_lineas`, `tarifa_sin_articulo`, `marca_desconocida`, `marca_sin_periodo`, `marca_sin_total`, `fecha_pasada`, `otro_cliente`, `con_facturas`, `parada`, `terminada`, `no_toca`,
`ninguna`, `sin_pendientes`, `revision_porcentaje`, `sin_precios_fijos`, `no_se_revisa` y `responsable`. Los demás son los de una factura.

`GET /facturas/lista?recurrenteId=` da las facturas que han salido de una. La factura guarda de cuál salió y su periodo (`factura_recurrente_id`, `periodo_desde`, `periodo_hasta`).

## En la interfaz clásica

**Ventas › Facturación periódica** tiene la lista con lo que hay que hacer. Al abrir una sale la misma ficha.

## Datos

`facturacion.factura_recurrente`, con sus líneas en `linea_recurrente`. Migración `FacturasPeriodicasCompletas`: las que ya había siguen igual, con precios fijos, sin periodo y emitiéndose solas. Las facturas que ya habían
emitido no se pueden enlazar con ellas, porque no se guardaba de cuál salían.

## Pruebas

- `tests/AlxorCore.Facturacion.Tests/FacturaRecurrenteTests.cs`: fechas, periodos, textos, revisión de precios, cuotas y estados.
- `tests/AlxorCore.IntegrationTests/FacturasPeriodicasEndpointsTests.cs`: alta, vista previa, emisión, lo que no sale, saltar, revisar, monedas y permisos.
- `frontend/src/pages/facturas-periodicas.test.tsx` y `frontend/src/clasica/facturasPeriodicas.test.ts`: las pantallas.
