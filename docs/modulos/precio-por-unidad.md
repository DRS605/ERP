# Precio por unidad pactada (kg / caja / palé)

Extensión del módulo **Facturación**. Permite **vender en una unidad** (p. ej. palés o cajas) pero
**fijar el precio en otra** (p. ej. €/kg), como en el comercio agroalimentario. Reproduce, en limpio,
el `Id_PrecioPor` de Hispatec.

## Cómo funciona

Una línea de factura/ticket puede llevar, además de la cantidad:

- `UnidadPrecio` — la unidad en la que se pacta el precio (p. ej. «kg»).
- `PrecioEnUnidadPrecio` — el precio en esa unidad (p. ej. 1,20 €/kg).
- `FactorPrecio` — unidades de precio por cada unidad de cantidad (p. ej. 400 kg por palé).

Cuando se indican, el **precio unitario** de la línea (por unidad de cantidad) se calcula solo:

```
PrecioUnitario = PrecioEnUnidadPrecio × FactorPrecio
```

Ejemplo: 2 palés a 1,20 €/kg con 400 kg/palé → precio unitario 480 €/palé → base 960 €.

El resto del cálculo (base, IVA, totales) no cambia: se usa el precio unitario resultante. Si no se
indica precio por unidad, la línea funciona como siempre (precio unitario directo). La base pactada
(€/kg y el factor) se **guarda y se expone** en la factura para que figure en el documento.

## Alcance

- Disponible en **facturas y tickets** (líneas de `LineaFactura`). Presupuestos, pedidos y albaranes
  mantienen su línea propia sin este campo (se podrá extender igual si hace falta).
- `LineaComando` y el DTO de línea (`LineaFacturaDto`) incluyen `UnidadPrecio`,
  `PrecioEnUnidadPrecio` y `FactorPrecio`.

## Persistencia

- Columnas `unidad_precio`, `precio_en_unidad_precio` y `factor_precio` en `linea_factura`
  (migración `PrecioPorUnidadPactada`).
