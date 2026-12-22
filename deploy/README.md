# Despliegue de Core Evolution

Artefactos para desplegar la API como **SaaS multi-tenant**. La estrategia (aislamiento por RLS, rol
restringido, migraciones controladas, ejecutor único de tareas) está en
[`docs/despliegue-cloud.md`](../docs/despliegue-cloud.md); aquí están los ficheros ejecutables.

## Imagen

El [`Dockerfile`](../Dockerfile) de la raíz construye la imagen de la API: compilación multi-etapa,
ejecución como usuario **no-root**, `HEALTHCHECK` sobre `/salud/vivo` y fuentes para los PDF.

```bash
docker build -t tu-registro/coreevolution-api:1.2.3 .
docker push    tu-registro/coreevolution-api:1.2.3
```

## Sondas de salud

| Ruta | Uso | Comprueba |
| --- | --- | --- |
| `/salud/vivo` | liveness / startup | Que el proceso responde (no toca la base de datos). |
| `/salud/listo` | readiness | Que la base de datos responde (no recibe tráfico si no). |
| `/salud` | comprobación simple | `{ "estado": "ok" }`. |

## Paso previo: rol restringido

La RLS que aísla las empresas **solo actúa con un rol sin superusuario**. Créalo una vez por base de
datos con el rol propietario, **después de migrar** (da permiso sobre los esquemas que existen):

```bash
psql "$URL_PROPIETARIO" -v DBNAME=alxor -v app_pass="'una-contraseña-fuerte'" \
  -f ../scripts/sql/rol-aplicacion.sql
```

## Opción A — Docker Compose (un host)

```bash
cd deploy
cat > .env <<'EOF'
POSTGRES_USER=alxor_owner
POSTGRES_PASSWORD=...
POSTGRES_DB=alxor
APP_DB_PASSWORD=...           # contraseña del rol alxor_app
JWT_CLAVE=...                 # mínimo 32 caracteres
IMAGE=tu-registro/coreevolution-api:1.2.3
EOF
docker compose -f docker-compose.prod.yml up -d
```

El servicio `migrate` aplica las migraciones (rol propietario) y termina; la `api` arranca después con
el rol restringido `alxor_app`.

## Opción B — Kubernetes

```bash
kubectl apply -f kubernetes/namespace.yaml
# Crea los secretos reales (ver kubernetes/secret.example.yaml); NO uses el ejemplo tal cual.
# Sustituye IMAGE_PLACEHOLDER por tu imagen en migrate-job.yaml y deployment.yaml.

kubectl -n coreevolution apply -f kubernetes/migrate-job.yaml
kubectl -n coreevolution wait --for=condition=complete job/coreevolution-migrate --timeout=300s

kubectl -n coreevolution apply -f kubernetes/deployment.yaml -f kubernetes/service.yaml \
  -f kubernetes/hpa.yaml -f kubernetes/ingress.yaml
```

Cada despliegue nuevo: publica la imagen, ejecuta el **Job de migración**, y luego renueva el
Deployment (con Helm/ArgoCD, el Job va como hook `pre-upgrade`/`pre-sync`).

## Notas de producción

- **PostgreSQL gestionado** (RDS/Cloud SQL/Azure) en región UE, con backups automáticos y PITR.
- **Secretos** en un gestor (Sealed Secrets, External Secrets, SOPS…), nunca en el repositorio.
- **Ficheros/copias**: la generación de PDF es al vuelo y los adjuntos/logos viven en la base de datos;
  solo las **copias del módulo Sistema** escriben a disco y, en cloud, deben apuntar a almacenamiento de
  objetos (pendiente).
- **Observabilidad**: logs centralizados y alertas sobre `/salud/listo`.
