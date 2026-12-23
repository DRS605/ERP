# Impuesto de los envases de plástico: modelo 592 y A22

Pantalla **Impuestos → Envases de plástico (592)** (`/impuesto-plastico`). Prepara las declaraciones del impuesto de la Ley 7/2022 (arts. 67
a 83) y de la Orden HFP/1314/2022 con lo que ya hay en compras, ventas y almacén. Qué plástico lleva cada artículo y cómo sale en la factura
está en [Catálogo](catalogo.md#impuesto-de-los-envases-de-plástico-a7f) y [Facturación](facturacion.md#impuesto-de-los-envases-de-plástico).

Una empresa puede tener que presentar varias, cada una con su CIP:

| Declaración | Quién | De dónde salen los datos |
| --- | --- | --- |
| 592 · Fabricante | Quien fabrica los envases | Producción y existencias del almacén, facturas y albaranes sin facturar |
| 592 · Compras en la UE | Quien los compra en otro país de la UE | Albaranes de compra con su fecha de salida y la factura del proveedor |
| A22 · Devolución | Quien los compró en España y los mandó fuera, o los destinó a otra cosa | Ventas fuera de España de lo no fabricado ni comprado en la UE |

El periodo es el trimestre, o el mes si la empresa declara el IVA cada mes (**Datos del impuesto**). Al entrar se abre el que toca presentar.

## Qué cuenta en cada una

**Fabricante.** El impuesto se devenga con la entrega. El libro lleva las existencias iniciales, lo fabricado (entradas del almacén que no son
compra, devolución ni traspaso), las entregas y las bajas. Lo que se pierde antes de entregarlo no tributa, pero hay que apuntarlo: **Libro y
almacén** compara lo que debería quedar con lo que hay y ofrece apuntar la diferencia.

**Compras en la UE.** Se devenga el día 15 del mes siguiente a la salida del transporte o, si es antes, el día de la factura del proveedor
(art. 74.3): da igual cuándo se apunte la recepción. Por eso la recepción pide la **fecha de salida**.

- Hasta 5 kg de plástico no reciclado al mes no tributan; con uno más, tributa todo (art. 75.f). Se mira por mes natural.
- Lo que después sale de España o se destruye está exento si pasa antes de que acabe el plazo de esa declaración, y si no, deduce lo que se
  pagó. Se reparte entre las compras de ese artículo, empezando por la más antigua.
- Si no hay nada que ingresar también se presenta, sin cuota.

**Devolución.** La pantalla propone las ventas a clientes de fuera de España; se pide con el justificante de que el proveedor pagó el impuesto.
Los demás motivos del artículo 81.1 se apuntan a mano.

Lo que quita una **factura rectificativa** no cambia la cuota hasta decir qué pasó: se devolvió para destruirlo o reciclarlo (deduce), no se
llegó a entregar (se quita de las entregas) o volvió al almacén para venderlo (no cambia nada).

## Presentar, pagar y anular

El modelo se presenta en la sede de la Agencia Tributaria; aquí se **registra** con su justificante y su NRC. Desde ese momento el periodo queda
guardado tal como estaba, con su libro: si después cambia algún documento, la pantalla avisa de lo que daría ahora, y sus apuntes no se tocan.
Un periodo no se presenta hasta que acaba.

- **A favor**: se compensa en las siguientes (caduca a los cuatro años) o, en la última del año, se pide la devolución.
- **Pagar o cobrar** apunta la fecha y, si se contabilizó, el asiento de banco.
- **Anular** reabre el periodo y deshace los asientos con otros contrarios. No se puede si otra declaración ya ha usado su saldo.

## Contabilidad

Solo con la contabilidad en modo Completo. Las cuentas 470, 4709 y 4755 se dan de alta al usarlas.

| Asiento | Debe | Haber |
| --- | --- | --- |
| Fabricante | Lo que falte entre la cuota y lo que dejaron las facturas en la 4755: `631` | `4755` |
| Compras en la UE | Cuenta de compra del artículo (`602` si no tiene) | `4755` |
| Devolución o A22 | `4709` | `4755` o la cuenta de compra |
| Pago · cobro | `4755` · banco | banco · `4709` |

Si en la 4755 hay bastante menos que la cuota, casi siempre faltan facturas por contabilizar: la pantalla lo avisa y no propone el asiento.

## Libro

El CSV sigue el orden y las claves de los libros del anexo V de la Orden (concepto, clave de producto, régimen fiscal, justificante, kilos y
contraparte). También se imprime en PDF. El plazo para enviarlo a la sede es el mes siguiente al de la declaración.

> El formato exacto del fichero que la sede admite para subir el libro de una vez no se ha podido consultar ni probar. Antes de usar el CSV para
> eso hay que compararlo con el diseño de la Agencia Tributaria.

## Límites

- Un solo establecimiento por CIP.
- Los plazos pasan al lunes si caen en fin de semana; los festivos no se tienen en cuenta.
- Lo devuelto al almacén y vendido otra vez vuelve a tributar en su nueva factura.
- Lo importado de fuera de la UE lo liquida la aduana y no entra aquí.

## API

| Método | Ruta | Permiso | |
| --- | --- | --- | --- |
| `GET` | `/impuesto-plastico?actividad=&ejercicio=&periodo=&destino=` | `contabilidad.leer` | Casillas, libro, cuadre, lo que hay por revisar y asiento previsto. Sin periodo, el que toca. |
| `GET` | `/impuesto-plastico/libro` | `contabilidad.leer` | Libro del periodo en CSV. |
| `GET` · `POST` | `/impuesto-plastico/presentadas` | `contabilidad.leer` · `contabilidad.gestionar` | Presentadas y registro de una. |
| `PUT` | `/impuesto-plastico/presentadas/{id}` | `contabilidad.gestionar` | Justificante y NRC. |
| `POST` | `/impuesto-plastico/presentadas/{id}/pago` · `/anular` | `contabilidad.gestionar` | Pago o cobro, y anulación. |
| `GET` · `PUT` | `/impuesto-plastico/datos` | `contabilidad.leer` · `contabilidad.gestionar` | CIP, periodicidad y contacto. |
| `GET` · `POST` · `PUT` · `DELETE` | `/impuesto-plastico/apuntes[/{id}]` | `contabilidad.leer` · `contabilidad.gestionar` | Apuntes a mano. |

El cálculo es dominio puro (`Contabilidad/Dominio/Plastico/CalculoPlastico.cs`) y recibe los datos por los puertos `IVentasPlastico`,
`IComprasPlastico` y `IFabricacionPlastico`. La compra guarda en `linea_albaran.plastico` el plástico que tenía el artículo al recibirlo.
