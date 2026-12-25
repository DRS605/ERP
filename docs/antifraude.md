# Cumplimiento antifraude (Ley 11/2021 · RD 1007/2023 · VeriFactu)

Cómo ALXOR Core cubre los requisitos del software de facturación antifraude, y qué queda fuera de
alcance a día de hoy.

## Requisitos y cómo se cubren

| Requisito | Estado | Dónde |
|---|---|---|
| **Integridad e inalterabilidad** de las facturas emitidas | ✅ | La factura emitida es **inmutable** (invariante F2): sin métodos de edición/borrado en el dominio y **sin endpoints PUT/DELETE**. Los datos fiscales se congelan al emitir (F4). |
| **Conservación** (no se borran) | ✅ | No hay borrado físico de facturas. Corregir = **rectificativa**; dejar sin efecto = **anulación** (cambia de estado, no se elimina). |
| **Trazabilidad / registro de eventos** | ✅ | Cada emisión, rectificación y anulación queda en el **registro de auditoría** (append-only, por empresa) y, además, genera un **registro VeriFactu con huella encadenada**. |
| **Huella (hash) y encadenamiento** | ✅ | SHA-256 sobre la cadena canónica AEAT de alta y de anulación (verificada con los ejemplos oficiales); cada registro encadena la huella del anterior de la empresa. La cadena está en `registro_facturacion`, con las altas **y** las anulaciones en orden, y no se bifurca: leer el último registro bloquea la cadena de la empresa hasta guardar el siguiente. |
| **Registro de facturación de alta** | ✅ | Se genera al emitir. El fichero cumple el esquema de la AEAT y se descarga en `GET /facturas/{id}/verifactu.xml` (con `?anulacion=true`, el de anulación). |
| **Registro de anulación** | ✅ | `POST /facturas/{id}/anular` con motivo obligatorio: estado → `Anulada`, huella de anulación encadenada. **No borra** la factura. |
| **Facturas rectificativas** | ✅ | `POST /facturas/rectificar` (**R1**, **R4** o **R5** según la causa), por sustitución o por diferencias: referencia a cada factura que corrige y su causa. |
| **QR de cotejo y leyenda** | ✅ | Según la modalidad de la empresa: no VERI*FACTU (QR `ValidarQRNoVerifactu`, sin leyenda; por defecto), VERI*FACTU (QR `ValidarQR` + leyenda) o SII (sin QR ni leyenda). En la factura A4 y en el ticket. |
| **Remisión a la AEAT** (VERI\*FACTU) | ✅ | Con el certificado de la empresa, en el orden en que se generan y con reintentos. Las respuestas, los rechazos y su corrección, en [VERI\*FACTU](modulos/verifactu.md). Falta la prueba en el entorno de la AEAT con un certificado real. |
| **Aviso permanente** de registros sin remitir | ✅ | Franja en todas las pantallas con cuántos hay y desde cuándo. |
| **Declaración responsable** | ⏳ | La pantalla la muestra cuando el fabricante la suscribe (`Verifactu:Fabricante`). |
| **Numeración correlativa sin huecos** | ✅ | Asignación atómica por serie/ejercicio (bloqueo de fila). |

## Anular vs. rectificar (guía rápida)

- **Rectificar**: cuando hay que **corregir importes/datos** de una factura correcta pero equivocada.
  Emite una rectificativa encadenada; la original pasa a `Rectificada` o, si solo se corrige lo que cambia, sigue valiendo.
- **Anular**: cuando la factura **no debió existir** (duplicada, emitida por error). No se borra:
  pasa a `Anulada`, con motivo y registro de anulación encadenado. Solo desde `Emitida` (una
  rectificada o ya anulada, no).

Ambas acciones están en la lista de facturas (botones **Rectificar** y **Anular**), solo sobre
facturas ordinarias emitidas.

## Fuera de alcance (documentado)

- **Envío en vivo del SII**: los registros se descargan en su formato; no se remiten.
- **Modalidad no VERI*FACTU completa**: falta la firma electrónica de cada registro y el registro de
  eventos que exige el reglamento a estos sistemas. El programa declara que solo cumple el reglamento en la
  modalidad VERI*FACTU, que será obligatoria desde el 6 de octubre de 2028 (RDL 43/2026). Hasta entonces, la
  modalidad por defecto es no VERI*FACTU.

> Nota: este documento describe el soporte del software; la conformidad formal (declaración
> responsable / certificación) corresponde al titular conforme a la normativa vigente.
