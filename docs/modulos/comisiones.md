# Comisiones de comerciales

Informe que **liquida las comisiones** de los comerciales en un periodo, cerrando el círculo del maestro
de comerciales: se dan de alta con su **% de comisión** y se asignan a los clientes; este informe calcula
cuánto hay que pagarle a cada uno.

## Cálculo

Para cada factura del periodo (en estado que cuenta como venta), se atribuye al **comercial congelado en
la propia factura** (`Factura.ComercialId`, fijado al emitir) y se acumula su **base imponible**. Así la
comisión refleja quién realizó la venta aunque después cambie el comercial habitual del cliente. En
facturas antiguas que aún no guardan ese dato, se cae al **comercial actual del cliente**
(`Cliente.ComercialId`). La comisión de cada comercial es su porcentaje sobre la base facturada:

```
comisión = Σ(base imponible de las facturas de sus clientes) × % comisión del comercial
```

- Las facturas de clientes **sin comercial asignado** se agrupan en una línea «Sin comercial» (sin
  comisión), para que la base cuadre con el total facturado.
- Se calcula sobre la **base imponible** (no sobre el total con IVA), que es lo habitual al liquidar
  comisiones de venta.

## Pantalla

*Análisis de gestión* muestra la tabla **«Comisiones de comerciales»**: por comercial, su %, nº de
facturas, base facturada y comisión; con el total a liquidar al pie. El periodo es el del selector de año
del análisis de gestión.

## API

- `GET /informes/comisiones?desde=&hasta=` — devuelve, por comercial, `BaseFacturada` y `Comision`, más
  los totales `BaseTotal` y `ComisionTotal`. Sin fechas, usa el ejercicio en curso.

> Nota: por ahora es un **informe** (foto del periodo). El registro contable/pago de la comisión
> liquidada (generar un gasto o un apunte al comercial) queda como posible incremento posterior.
