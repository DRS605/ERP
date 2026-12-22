# Sistema: estado y copias de seguridad

Módulo transversal pensado para **empresas serias**: lo primero que pregunta una empresa es «¿y mis
datos están a salvo?». Da dos cosas:

1. **Panel de estado del sistema** — de un vistazo: versión, salud de la base de datos, tamaño de los
   datos, número de empresas y cuándo fue la última copia.
2. **Copias de seguridad** — respaldo completo de la base de datos, automático cada día y a demanda,
   con descarga.

Como una copia es de **toda la base de datos** (todas las empresas de la instalación), estos endpoints
son **sólo para el administrador de la plataforma** (`Plataforma:Administradores`, lista de correos),
igual que el panel de instalaciones.

## Endpoints

Todos bajo `/sistema`, autenticados y restringidos al administrador (si no, `403 Prohibido`).

| Método | Ruta | Qué hace |
| --- | --- | --- |
| `GET` | `/sistema/estado` | Estado del sistema (versión, BD, tamaño, nº de empresas, copia automática, última copia). |
| `GET` | `/sistema/copias` | Lista las copias disponibles (nombre, fecha, tamaño). |
| `POST` | `/sistema/copias` | Crea una copia ahora mismo. |
| `GET` | `/sistema/copias/{nombre}` | Descarga una copia (con guarda anti-«path traversal»). |

## Cómo funciona la copia

Se usa `pg_dump` en **formato comprimido** (`-Fc`), que se restaura con `pg_restore`. El archivo se
llama `core-evolution_AAAAMMDD_HHmmss.backup` (las hechas antes del cambio de nombre, `alxor_…`, se siguen
listando, descargando y podando) y se guarda en la carpeta configurada. Tras cada copia se **podan**
las antiguas según la retención.

- `pg_dump` se localiza por configuración (`Backups:PgDump`), por rutas habituales
  (`C:\Program Files\PostgreSQL\<versión>\bin` en Windows, `/usr/bin` en Linux) y, por último, por el
  `PATH`. Si no se encuentra, la copia devuelve un error claro en vez de romper nada.
- La copia no lleva permisos (`--no-privileges`): los del rol de la aplicación se vuelven a dar al arrancar, así que se
  puede restaurar en otro equipo. En cloud hay que volver a ejecutar `scripts/sql/rol-aplicacion.sql` después.
- La contraseña de la conexión se pasa a `pg_dump` por la variable de entorno `PGPASSWORD`, nunca en la
  línea de órdenes.

## Copia automática diaria

`ServicioCopiasDiarias` (proceso en segundo plano) hace una copia una vez al día a la hora configurada
(por defecto, las 3:00 de la península, aunque el servidor esté en otra zona). Se puede apagar con `Backups:Automatica = false`.

## Configuración (sección `Backups`)

```json
"Backups": {
  "Carpeta": null,        // dónde guardar las copias; por defecto, «copias» junto al programa
  "PgDump": null,         // ruta a pg_dump; por defecto se busca sola
  "HoraDiaria": 3,        // hora (0-23) de la copia automática
  "Retener": 14,          // cuántas copias se conservan
  "Automatica": true      // copia diaria encendida
}
```

## Interfaz

En **Ajustes** aparece, sólo para el administrador, el panel **«Sistema · copias de seguridad»** con
las tarjetas de estado, el botón **«Copia ahora»** y la lista de copias con descarga.
