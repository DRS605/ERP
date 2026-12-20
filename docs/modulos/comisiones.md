# Comisiones de comerciales

Informe que **calcula las comisiones** de los comerciales en un periodo, cerrando el círculo del maestro
de comerciales (ver *Terceros → Comerciales / agentes*): se dan de alta con su **comisión general** y sus
**comisiones particulares** (por cliente, por familia de artículos o por ambas) y se asignan a los clientes;
este informe dice cuánto le corresponde a cada uno.

## Cálculo

Cada factura del periodo que cuenta como venta (no anulada ni rectificada) se atribuye al **comercial
fijado en la propia factura** (`Factura.ComercialId`, tomado al emitir del cliente o elegido a mano), de
modo que la comisión es de quien hizo la venta aunque después cambie el comercial habitual del cliente.

- **Facturas emitidas desde T7b1** (`ComisionCongelada`): cada línea guarda el **% que le tocó al emitirla**
  según las reglas del comercial en ese momento (cliente + familia → cliente → familia más cercana →
  general). La comisión de la factura es la suma de `base de la línea × % de la línea`. Cambiar una regla
  no altera lo ya facturado; la rectificativa conserva el % de la original en lo que corrige.
- **Facturas anteriores y tickets** (sin % por línea): `base imponible × comisión general del comercial`.
  Si la factura no guardaba comercial, cuenta el **comercial actual del cliente**.

```
comisión del comercial = Σ facturas congeladas (Σ base de línea × % de línea)
                       + Σ resto de facturas (base imponible × % general)
```

- Las facturas sin comercial se agrupan en «Sin comercial» (sin comisión), para que la base cuadre con el
  total facturado.
- Se calcula sobre la **base imponible** (no sobre el total con IVA).
- **% medio** = comisión × 100 / base facturada: muestra el efecto de las reglas particulares frente al %
  general.

## Pantalla

*Análisis de gestión → Cobros y pagos* (clásica) e *Informes* (React) muestran la tabla **«Comisiones de
comerciales»**: código, comercial (con su clase, vendedor o agente), de quién depende, % general, nº de
facturas, base facturada, % medio y comisión; con el total al pie. El periodo es el del selector de año.

## API

- `GET /informes/comisiones?desde=&hasta=` — por comercial: `Codigo`, `Comercial`, `Tipo`, `Responsable`,
  `ComisionPorcentaje` (general), `NumFacturas`, `BaseFacturada`, `PorcentajeMedio` y `Comision`; más los
  totales `BaseTotal` y `ComisionTotal`. Sin fechas, usa el ejercicio en curso.

> Pendiente (T7b2): la **liquidación** de comisiones (devengo al facturar o al cobrar, congelar lo
> liquidado, rectificativas que restan, factura del agente como gasto con su IVA e IRPF, anular e impreso).
