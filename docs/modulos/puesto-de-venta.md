# Puesto de venta (TPV)

Donde se vende en el mostrador: **Ventas › Puesto de venta (TPV)** (`/tpv`). Es una pantalla React; la interfaz clásica abre la misma, a toda la ventana. Sustituye al TPV que tenía la clásica.

## Vender

- **Artículos.** Salen los que más se venden (de los últimos 90 días y, si faltan, los demás por orden), con su precio con IVA y lo que queda en el almacén. Se tocan, se buscan por nombre, referencia o familia, o se
  leen con el lector o con la cámara del móvil. Leer el código de una caja añade las unidades que lleva.
- **Precio.** El de la tarifa del cliente o, sin cliente, el de la tarifa general, con sus ofertas, tramos y descuentos (`tarifas.md`). Se calcula siempre en el servidor. Se puede poner otro precio u otro descuento a
  una línea, o un descuento a todo el ticket, salvo en lo que tiene una tarifa que no deja cambiarlo.
- **Otro concepto.** Lo que no está en el catálogo se cobra escribiendo qué es, cuánto vale con IVA y con qué IVA.
- **Cliente.** No hace falta. Si se dice, se le aplican sus precios, su recargo de equivalencia y sus bloqueos, y el ticket lleva su nombre, su NIF y su domicilio (art. 7.2 del Reglamento de facturación).
- **A medias.** Un ticket se deja a medias con un nombre para atender a otra persona, y se sigue desde cualquier puesto de la empresa. Solo lo recupera uno. El que se está haciendo se guarda además en el navegador, por si se
  cierra la ventana.

Teclas: **F2** cobrar, **F4** cliente, **F8** dejar a medias.

## Cobrar

Se paga de una o de varias maneras a la vez (efectivo, tarjeta, Bizum, transferencia, cheque), y en efectivo se dice cuánto da el cliente y sale el cambio. Cada parte queda como un cobro en Tesorería. Al
terminar se imprime solo, si está marcado **Imprimir al cobrar** (se recuerda en ese navegador).

- **La caja.** Si la empresa lleva cajas, se cobra en la de ese puesto y tiene que estar abierta. Desde **Caja …** se ve cómo va, se apuntan entradas y salidas y se cierra contando (`cajas.md`).
- **Efectivo.** Desde 1.000 € no se ofrece: la ley no lo permite, ni para una parte (`cajas.md`).
- **Dejar a deber.** Solo un cliente identificado puede dejar una parte o todo sin pagar. Cuenta en su riesgo como cualquier factura, y vence según su forma de pago.
- **Factura en lugar de ticket.** Con **Factura** se emite una factura completa con los mismos precios y ya cobrada. Hace falta el cliente. No lleva cargos, descuento por pronto pago ni retención.
- **Cuándo hay que hacer factura.** El programa lo dice y no deja hacer el ticket:
  - pasa de 3.000 € con IVA (el máximo para la venta al por menor);
  - pasa de 400 € y el cliente es una empresa o un profesional (art. 4 del Reglamento: los 3.000 € son para quien compra para sí);
  - el cliente es intracomunitario, de exportación, exento o con inversión del sujeto pasivo.
- **Si el total cambia.** Si entre que se dice y se cobra cambia un precio, no se cobra: se enseña el total nuevo.
- **Si se corta la conexión.** Volver a cobrar no lo emite dos veces: el ticket lleva su identificador desde que se empieza.
- Una factura que tenga que aprobar alguien no se puede hacer en el mostrador.

## Después

**Últimas ventas** enseña las de los últimos días, con cómo se pagaron y lo que se debe. Desde ahí se vuelven a imprimir, se mandan por correo o se abre su ficha para devolver, rectificar o anular. **Cobrado hoy** suma lo cobrado
por cada forma de pago; con cajas, su sitio lo ocupa la caja.

Se imprime en la impresora de tickets (80 mm) directamente desde el navegador, sin abrir el PDF. Una factura del mostrador sale en el mismo papel con todo lo que lleva una factura; en hoja, desde su ficha.

## Cierre de periodo

Los tickets se pueden bloquear en **Parámetros › Bloqueos de periodo**, aparte de las facturas. Antes no salían en la lista.

## API

| Método | Ruta | Permiso | Para qué |
|---|---|---|---|
| `POST` | `/tickets` | `factura.emitir` (y `cobro.registrar` si lleva cobros) | Emite el ticket o la factura, y los cobros |
| `POST` | `/tickets/prever` | `factura.emitir` | Lo que sumaría, línea a línea, y si necesita factura |
| `GET` | `/tickets/opciones` | `factura.emitir` | Formas de pago y topes |
| `GET` | `/tickets/articulos` | `factura.emitir` | Los de la rejilla: `texto`, `familiaId`, `clienteId`, `almacenId` |
| `GET` | `/tickets/ultimos` | `factura.emitir` | Las últimas ventas |
| `GET` `POST` | `/tickets/aparcados` | `factura.emitir` | Los que están a medias |
| `POST` `DELETE` | `/tickets/aparcados/{id}/recuperar`, `/tickets/aparcados/{id}` | `factura.emitir` | Seguir con uno, o borrarlo |
| `GET` | `/facturas/{id}/rollo.svg`, `/facturas/{id}/pdf?rollo=true` | `factura.leer` | El papel de 80 mm |

En cada línea, `precioConIva` es el de la etiqueta y `precioUnitario`, sin IVA. Sin ninguno de los dos, el de la tarifa. `totalPrevisto` es lo que se le ha dicho al cliente: si no es lo que suma, `ticket.total_distinto`
(409) y no se emite nada.

## Por dentro

Un ticket es una **factura simplificada**: la misma tabla `factura`, con `tipo_factura = Simplificada`, su serie (`T`) y su sitio en los libros de IVA, el SII y VERI\*FACTU (`facturacion.md`). `Factura.Mostrador` (jsonb) guarda
la hora, quién atendió, los cobros con lo entregado y lo que quedó a deber, tanto en un ticket como en una factura del mostrador. `Factura.PreciosConIvaIncluido` dice que la cuenta se hizo con el IVA dentro: la base sale de lo que se cobra, y una
rectificativa la vuelve a hacer igual.

El número se pide cuando ya no puede fallar nada, así que un ticket rechazado no deja hueco en la serie. Los cobros se apuntan después de emitirlo: si algo falla justo entonces, el ticket queda pendiente de cobro y se ve en **Cobros**.

Migración `VentaEnMostrador`. Pruebas: `VentaMostradorTests`, `PuestoDeVentaEndpointsTests`, `TicketsEndpointsTests`, y en la pantalla `mostrador.test.tsx`.
