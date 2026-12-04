# Cargos y abonos de documento (portes, comisiones, descuentos globales)

Extensión del módulo **Facturación**. Permite añadir a una factura **cargos** (portes, comisiones…) y
**abonos** (descuentos globales) a nivel de documento, además de las líneas de producto.

## Cómo funciona

`EmitirFacturaComando` admite una lista opcional de **cargos**:

```
CargoComando(Concepto, Valor, CodigoIva, Porcentaje = false, EsAbono = false)
```

- `Porcentaje = false` → `Valor` es un **importe fijo** (p. ej. 10 € de portes).
- `Porcentaje = true` → `Valor` es un **% sobre el neto** de las líneas de producto (p. ej. 3% de comisión).
- `EsAbono = true` → **resta** (descuento global).

Cada cargo/abono se **expande a una línea** de la factura con su propio IVA, de modo que entra en la
base, el IVA y el total con total corrección fiscal (y queda reflejado en el documento, el libro de IVA
y VeriFactu). El % se calcula sobre el neto de las líneas de producto, no sobre otros cargos.

Ejemplo: línea 100 € + portes 10 € + comisión 3% (= 3 €) → base **113 €**, IVA 21% **23,73 €**,
total **136,73 €**.

## Detalles

- Los importes de abono generan líneas con importe negativo; para ello esas líneas llevan el permiso
  `PermiteImporteNegativo` (las líneas de producto siguen sin admitir precio negativo).
- Disponible en la **emisión de facturas**. No requiere cambios de base de datos (los cargos son líneas).
- Modelarlos como líneas evita el reparto interno de Hispatec (que es un detalle de analítica) y mantiene
  intacta la trazabilidad fiscal del documento.
