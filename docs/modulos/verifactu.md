# VERI\*FACTU: remisión de los registros de facturación

Envío a la AEAT de los registros de alta y de anulación que genera cada factura, ticket y rectificativa. El contenido del registro (importes, claves, huella
y encadenamiento) está en [Facturación](facturacion.md#verifactu-huella-encadenamiento-y-qr); aquí, la remisión, las respuestas y las correcciones.

**Pantalla**: Impuestos › VERI\*FACTU, con cuatro vistas: Registros, Envíos, Configuración y Sistema.

## Calendario

| Norma | Qué fija |
|---|---|
| [RD 1007/2023](https://www.boe.es/eli/es/rd/2023/12/05/1007) | Requisitos de los programas de facturación. |
| [Orden HAC/1177/2024](https://www.boe.es/eli/es/o/2024/10/17/hac1177) | Formato, huella, QR, servicio web, control de flujo y declaración responsable. |
| [RDL 43/2026](https://www.boe.es/eli/es/rdl/2026/11/24/43) | Obligatorio para todos los contribuyentes desde el **6 de octubre de 2028**. Antes es voluntario. |

Quien lleva sus libros por el SII queda fuera.

## Puesta en marcha

1. **Servidor**: NIF y datos de quien fabrica el programa en `Verifactu:Fabricante`. Constan en cada registro.
2. **Certificado**: Configuración › Cargar certificado (`.pfx` o `.p12`, con su contraseña). Vale el de representante de la empresa, el de sello o el de un
   tercero autorizado: con el de un tercero se indican también el NIF y el nombre del representante.
3. **Pruebas**: es el entorno inicial. La AEAT contesta como en producción, sin efectos fiscales; las facturas salen impresas con «VERI\*FACTU · PRUEBAS» y
   «Documento de prueba, sin efectos fiscales».
4. **Modalidad**: «Activar» cambia la empresa a VERI\*FACTU (`PUT /empresas/actual/modalidad-facturacion`).
5. **Producción**: se cambia el entorno en Configuración. Desde el primer registro aceptado ya no se vuelve a pruebas. Los registros de pruebas que queden
   pendientes no se remiten a producción.

| Código | Por qué no se activa |
|---|---|
| `verifactu.sin_fabricante` | Falta el NIF del fabricante en el servidor. |
| `verifactu.nif_empresa` | El NIF de la empresa no es válido. |
| `verifactu.sin_certificado`, `verifactu.certificado_caducado` | Sin certificado en vigor. |
| `verifactu.serie` | Una serie de facturas, tickets o rectificativas tiene signos que la AEAT no admite. |

**Permanencia**: quien remite en producción lo hace al menos hasta el 31 de diciembre. «Finalizar remisión» lo comunica a la AEAT en los envíos (`FechaFinVeriFactu`) y
la modalidad se puede cambiar a partir del 1 de enero. Al SII se puede pasar en cualquier momento.

## Remisión

`ServicioVerifactu` mira cada 15 segundos qué empresas tienen registros pendientes. Solo trabaja una instancia del programa (`CerrojoTareas`) y atiende cuatro empresas a la vez.
`RemitirRegistros` hace el envío de una:

1. Toma los registros pendientes en el orden en que se generaron, hasta 1.000, y los aparta con el envío (`EnCurso`).
2. Los remite por SOAP con el certificado de la empresa (`ClienteAeat`).
3. Anota la respuesta de cada uno, el CSV, la espera hasta el siguiente envío y el fichero recibido.

Entre dos envíos se espera lo que pide la AEAT (60 segundos al principio), salvo que haya otros 1.000 registros. «Remitir ahora» adelanta el reintento de una incidencia,
pero no se salta esa espera. Facturar nunca espera a la AEAT.

| Situación | Resultado |
|---|---|
| Sin conexión, servicio caído o respuesta ilegible | Los registros vuelven a la cola. Reintento con espera creciente, de una hora como máximo, y con `Incidencia = S`. |
| El programa se para durante un envío | A los cinco minutos se dan por no contestados y se remiten otra vez. Si la AEAT ya los tenía, su rechazo por duplicado se toma como la respuesta que se perdió. |
| La AEAT devuelve el envío entero por el formato | El siguiente lleva la mitad, hasta aislar el registro que falla, que queda rechazado. Los demás se remiten. |
| Certificado caducado o cifrado en otra instalación | No se envía y consta como incidencia hasta cargar otro. |

### Estados del registro

| Estado | Significado |
|---|---|
| No remitido | Se generó con la empresa en otra modalidad. No se remite. |
| Pendiente, En curso | En la cola o en un envío sin contestar. |
| Aceptado | Consta en la AEAT. |
| Aceptado con errores | Consta, pero hay que corregirlo. |
| Rechazado | No consta. Hay que corregirlo. |

### Avisos

- **Franja en todas las pantallas** mientras haya registros sin remitir por una incidencia (cuántos y desde cuándo), por corregir o un certificado a punto de caducar (art. 16 de la Orden).
- **Aviso interno al responsable** (Configuración › Responsable; de inicio, quien cargó el certificado): tras tres intentos fallidos, cuando hay rechazos o errores, y a 30 días, a 7 y al caducar el certificado.

## Corrección

Un registro no se modifica: se genera **otro**, encadenado al último, con los datos corregidos.

| Registro | Corrección | Marcas |
|---|---|---|
| Alta rechazada | «Subsanar» | `Subsanacion = S`, `RechazoPrevio = X` |
| Alta aceptada con errores | «Subsanar» o «Marcar como revisado» | `Subsanacion = S` |
| Anulación rechazada | «Repetir anulación» | `RechazoPrevio = S` |
| Anulación de una factura cuya alta no consta | Se marca sola | `SinRegistroPrevio = S` |

En «Subsanar» se cambian la descripción, el nombre del destinatario, si su NIF no consta en el censo (se declara con el tipo 07), la clave de régimen y la calificación. Los importes, el IVA y el NIF del
cliente constan en la factura y se corrigen con una **rectificativa** (RD 1619/2012, art. 15): una operación con IVA repercutido no se puede declarar exenta desde aquí
(`verifactu.requiere_rectificativa`).

## Sistema

- **Comprobar cadena**: vuelve a calcular la huella de todos los registros y comprueba que cada uno sigue al anterior. Dice cuáles no cuadran.
- **Sistema informático**: nombre, código (`CE`), versión, número de instalación (uno por empresa) y fabricante, como se declaran.
- **Declaración responsable** (art. 15 de la Orden): se muestra cuando el fabricante la suscribe, con `Verifactu:Fabricante:Suscrita` y `Lugar`. Mientras tanto, «Pendiente de suscribir por el fabricante».

## Certificado

Se guarda **cifrado** en la base de datos, sin su contraseña, y ningún servicio lo devuelve. La clave de cifrado está **fuera de la base de datos**: en la carpeta de `Seguridad:CarpetaClaves` o, si está vacía, en
la del usuario que ejecuta el programa.

- Una copia de la base de datos no contiene la clave: por sí sola no sirve para usar el certificado.
- **Al cambiar de servidor** se copia también esa carpeta. Sin ella, el certificado se vuelve a cargar; no se pierde ningún registro.
- Con **varias instancias**, todas usan la misma carpeta.

## Configuración del servidor

```json
"Verifactu": {
  "Fabricante": { "NombreRazon": "Map Technology", "Nif": "", "Direccion": "", "Telefono": "", "Correo": "", "Web": "", "Suscrita": null, "Lugar": "" },
  "Activo": true,
  "Direccion": ""
},
"Seguridad": { "CarpetaClaves": "" }
```

| Clave | Uso |
|---|---|
| `Verifactu:Fabricante` | Quien fabrica el programa. Sin `Nif` no se activa VERI\*FACTU. |
| `Verifactu:Activo` | `false` detiene la remisión automática en esa instancia. Los registros quedan en la cola. |
| `Verifactu:Direccion` | Otra dirección a la que remitir, para un simulador. Vacía, las de la AEAT. **Nunca en producción.** |
| `Seguridad:CarpetaClaves` | Dónde se guardan las claves de cifrado. |

El servidor necesita salida HTTPS a:

| Entorno | Certificado de persona o representante | Certificado de sello |
|---|---|---|
| Producción | `www1.agenciatributaria.gob.es` | `www10.agenciatributaria.gob.es` |
| Pruebas | `prewww1.aeat.es` | `prewww10.aeat.es` |

## API

| Método | Ruta | Permiso | Descripción |
|---|---|---|---|
| `GET` | `/verifactu` | `factura.leer` | Configuración, certificado y cómo va la remisión. |
| `GET` | `/verifactu/aviso` | `factura.leer` | Lo que muestra la franja. **204** si no hay nada. |
| `PUT` | `/verifactu/configuracion` | `empresa.ajustes` | Entorno, representante, responsable y fin de la remisión. |
| `POST`, `DELETE` | `/verifactu/certificado` | `empresa.ajustes` | Carga `{ fichero, clave }` (en base64) o quita el certificado. |
| `GET` | `/verifactu/registros` | `factura.leer` | Registros, con `situacion`, `desde`, `hasta`, `texto` y `envioId`. |
| `GET` | `/verifactu/registros/{id}`, `/{id}/xml` | `factura.leer` | Un registro con lo que declara, y su fichero. |
| `POST` | `/verifactu/registros/{id}/subsanar` | `factura.emitir` | `{ descripcion, destinatario, noCensado, claves: [{ parte, claveRegimen, calificacion }] }`. |
| `POST` | `/verifactu/registros/{id}/revisado` | `factura.emitir` | Da por revisado un aceptado con errores. |
| `GET` | `/verifactu/facturas/{id}` | `factura.leer` | Los registros de una factura. |
| `GET`, `POST` | `/verifactu/envios` | `factura.leer`, `factura.emitir` | Historial de envíos, o remitir ahora. |
| `GET` | `/verifactu/envios/{id}/respuesta` | `factura.leer` | La respuesta de la AEAT, como llegó. |
| `POST` | `/verifactu/cadena` | `factura.leer` | Comprueba la cadena. |

## Base de datos

- `facturacion.registro_facturacion`: además del registro, su `estado`, el envío, los intentos y la respuesta. Los registros anteriores a la migración quedan como «No remitido».
- `facturacion.envio_verifactu`: cada envío con su resultado y la respuesta recibida.
- `facturacion.configuracion_verifactu`: una fila por empresa.
- Migración `RemisionVerifactu`.

## Pruebas

- `RemisionVerifactuTests` (unitarias) y `RemisionVerifactuEndpointsTests` (integración), con una AEAT simulada (`Aeat/AeatSimulada.cs`) que valida cada envío con los esquemas oficiales.
- `frontend/src/pages/verifactu.test.tsx`.

> La remisión está comprobada con la AEAT simulada y con un servidor HTTPS que exige certificado de cliente. **Falta la prueba en el entorno de pruebas de la AEAT**, que requiere un certificado electrónico real.

## No incluido

- **Modalidad no VERI\*FACTU completa**: la firma electrónica de cada registro y el registro de eventos que exige el Reglamento a los programas que no remiten. El programa declara que solo cumple en la modalidad VERI\*FACTU
  (`TipoUsoPosibleSoloVerifactu = S`).
- Consulta de lo que consta en la AEAT y respuesta a sus requerimientos.
