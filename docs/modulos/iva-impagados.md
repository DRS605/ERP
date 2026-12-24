# El IVA de las facturas que no se cobran

El IVA de una factura se ingresa aunque el cliente no la pague. La ley deja recuperarlo (LIVA, art. 80) con una **factura rectificativa** si se cumplen unas condiciones y unos plazos.
La pantalla **Impuestos › IVA de impagados** (`/iva-impagados`) dice de qué facturas se puede, hasta cuándo y qué falta, hace la rectificativa y recuerda lo que queda después.

La venta **no cambia**: no se tocan las existencias, ni las comisiones, ni los informes de ventas, y el cliente **sigue debiendo la base** en su factura. Solo deja de deber el impuesto.

## Cuándo se puede

`ReglasIvaImpagado.Evaluar` (dominio de Facturación) mira cada factura vencida, o de un cliente en concurso:

| | Cliente en concurso (art. 80.Tres) | Incobrable (art. 80.Cuatro) |
|---|---|---|
| Clave | **R2** | **R3** |
| Desde | El auto que lo declara, si la factura es anterior | 6 meses desde que se devengó el IVA; **1 año** en una empresa grande. Y siempre vencida |
| Hasta | 3 meses desde que se publicó en el BOE | 18 meses desde el devengo |
| Qué hace falta | Los datos del concurso en la ficha del cliente | Haberle **reclamado** el cobro por vía judicial, notarial u otra que deje constancia (un burofax). A un ente público no se le reclama: hace falta el certificado de su interventor o tesorero |

- **Empresa grande** es la que vendió más de 6.010.121,04 € el año anterior. Se mira solo con las ventas; si no están en el programa, se dice con el parámetro `iva.gran_empresa`.
- Si se vendió a pagar en **más de un año**, los plazos cuentan desde el vencimiento de cada parte y cada una va por su lado. Lo cobrado salda antes las más antiguas.
- **No se recupera** (art. 80.Cinco): lo avalado o asegurado, lo de un cliente vinculado a la empresa, lo de uno de fuera de España (salvo en concurso dentro de la UE), los tickets y lo que no lleva IVA.
  De un **particular**, solo si la base pasa de 50 €. Tampoco lo que va en una **remesa** que el banco aún puede cobrar.
- Lo que no se puede dice por qué (`impago.no_se_puede`).

En la ficha del cliente, pestaña **Fiscal**: si es un particular, si está vinculado a la empresa y su concurso (auto, publicación en el BOE, juzgado, procedimiento, administrador y su
email y, cuando acabe, cuándo y por qué).

## Recuperarlo

Se eligen las facturas y sale una rectificativa **por cliente** (en otra moneda, una por factura), con la vista previa antes de emitirla. Lleva una línea por factura y tipo de IVA con la base no cobrada en
negativo y dice el artículo de la ley. Si una falla, las demás se hacen (`fallos`).

| Dónde | Qué hace |
|---|---|
| Lo que se debe | De cada factura se descuenta solo el **impuesto**, con un movimiento «IVA recuperado» que no pasa por caja ni se deshace suelto (`movimiento.de_impago`). La rectificativa queda saldada |
| Contabilidad | Un asiento solo con el impuesto: Debe 477 / Haber 430 |
| 303 y 390 | En las casillas de rectificativas, el día en que se hace |
| 347 | Las de concurso restan de lo declarado. Las de incobrables, no: la norma no las nombra |
| Ventas, márgenes, comisiones, panel, 349 | No cuentan |
| VERI*FACTU, SII | `R2` o `R3`, por diferencias |
| Facturae | El bloque `Corrective` con el código 80 (concurso) u 85 (incobrable) |

Con el IVA recuperado, la factura no se corrige ni se anula sin volver a repercutirlo antes (`rectificativa.iva_recuperado`) y la reclamación que lo permitió no se quita (`impago.en_uso`).

## Después

1. **Mandársela al cliente** y, si está en concurso, también al administrador: su email sale ya marcado al enviarla.
2. **Comunicárselo a Hacienda** antes de un mes, con el modelo 952 en su sede electrónica. Aquí se anota cuándo y el justificante; el programa no lo presenta.

La pestaña **Recuperado** dice qué le falta a cada una y avisa si se ha pasado el plazo.

## Volver a repercutirlo

Otra rectificativa, con la misma clave y en positivo, en estos casos:

| Motivo | De cuáles |
|---|---|
| Hay un acuerdo de cobro, o se deja de reclamar | R3 |
| Es un particular y ha pagado después | R3, solo por lo que ha pagado |
| Su concurso se concluye porque se revoca, se paga a todos o los acreedores desisten | R2 |

El cliente debe ese IVA en la rectificativa nueva y la base en su factura. Si un particular paga después o el concurso se concluye así, la pantalla avisa. Una factura cuyo IVA se ha vuelto a repercutir no
se propone otra vez.

## API

| Método | Ruta | Qué hace |
|---|---|---|
| GET | `/iva-impagados` | Las facturas sin cobrar, con la situación de su IVA |
| GET | `/iva-impagados/{facturaId}` | La de una factura (204 si no hay nada que mirar) |
| POST | `/iva-impagados/prever` | Cómo saldrían las rectificativas |
| POST | `/iva-impagados` | Las emite: `{ facturaIds, fecha, motivo }` → `{ hechas, fallos }` |
| POST | `/iva-impagados/reclamaciones` | Anota una reclamación en una o varias facturas |
| DELETE | `/iva-impagados/{facturaId}/reclamaciones/{id}` | La quita |
| PUT | `/iva-impagados/{facturaId}/garantizado` | Lo que está avalado o asegurado |
| GET | `/iva-impagados/recuperaciones` | Lo recuperado, con lo que falta por hacer |
| PUT | `/iva-impagados/recuperaciones/{id}/comunicacion` | Cuándo se le comunicó a Hacienda |
| POST | `/iva-impagados/recuperaciones/{id}/volver-a-repercutir` (y `/prever`) | Lo vuelve a repercutir |

Leer pide `factura.leer`; lo demás, `factura.emitir`.

## Persistencia y pruebas

- Migraciones `DatosDeImpagoDelCliente` (Terceros: `es_particular`, `es_vinculado`, `concurso`) e `IvaDeImpagados` (Facturación: lo reclamado y lo garantizado en la factura, la comunicación a Hacienda y a
  cuál vuelve a repercutir en la rectificativa).
- `IvaDeImpagadosTests` (reglas y plazos, límites de cada uno), `IvaDeImpagadosEndpointsTests` (recorrido entero con su asiento, impuestos, impreso y registros; concurso; particular; a plazos; en otra moneda;
  comisiones; aislamiento) y React `iva-impagados.test.tsx`.

## Lo que no hace

- Presentar el modelo 952.
- El IGIC: tiene su propia norma.
- El deterioro contable del crédito (694/490), que llega con el módulo de Contabilidad.
