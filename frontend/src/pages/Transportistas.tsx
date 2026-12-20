import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { nombreTipoTransportista, TIPOS_TRANSPORTISTA, type TipoTransportista, type Transportista } from "../lib/transportistas";
import { FichaTransportista } from "./FichaTransportista";

type Filtro = "todos" | TipoTransportista;

const CORTO: Record<TipoTransportista, string> = { Agencia: "Agencias", Carretera: "Carretera", Propio: "Medios propios" };

/** Transportistas del grupo: código, clase, NIF, teléfono de tráfico, acreedor de portes, flota, conductores y uso. */
export function Transportistas() {
  const toast = useToast();
  const [transportistas, setTransportistas] = useState<Transportista[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [filtro, setFiltro] = useState<Filtro>("todos");
  const [verBajas, setVerBajas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Transportista[]>("/transportistas").then(setTransportistas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  // La ficha se abre a página completa con su dirección (/transportistas/{id}, /transportistas/nuevo).
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(transportistas, {
    cargar: (id) => api.get<Transportista>(`/transportistas/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const visibles = useMemo(() => (transportistas ?? []).filter((t) => (verBajas || t.activo) && (filtro === "todos" || t.tipo === filtro)), [transportistas, verBajas, filtro]);
  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return visibles;
    return visibles.filter((t) =>
      [t.codigo, t.nombre, t.nifFiscal, t.telefono, t.email, t.poblacion, t.proveedor, t.autorizacion, ...t.vehiculos.map((v) => v.matricula)]
        .some((v) => (v ?? "").toLowerCase().includes(q)),
    );
  }, [visibles, busqueda]);
  const cuantos = (f: Filtro) => (transportistas ?? []).filter((t) => (verBajas || t.activo) && (f === "todos" || t.tipo === f)).length;
  const bajas = (transportistas ?? []).filter((t) => !t.activo).length;

  const columnas: Columna<Transportista>[] = [
    { clave: "codigo", titulo: "Código", render: (t) => (t.codigo ? <span className="mono">{t.codigo}</span> : "—") },
    {
      clave: "nombre",
      titulo: "Transportista",
      valor: (t) => t.nombre,
      render: (t) => (
        <>
          <strong>{t.nombre}</strong>
          {!t.activo && <span className="pill err marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "tipo", titulo: "Clase", filtro: "opciones", valor: (t) => nombreTipoTransportista(t.tipo), render: (t) => <span className="pill">{nombreTipoTransportista(t.tipo)}</span> },
    { clave: "nif", titulo: "NIF", render: (t) => <span className="mono">{t.nifFiscal ?? "—"}</span> },
    { clave: "telefono", titulo: "Teléfono de tráfico", render: (t) => t.telefono ?? "—" },
    { clave: "acreedor", titulo: "Factura los portes", valor: (t) => t.proveedor ?? "", render: (t) => (t.tipo === "Propio" ? "Medios propios" : t.proveedor ?? "—") },
    { clave: "vehiculos", titulo: "Vehículos", numerica: true, valor: (t) => t.vehiculos.filter((v) => v.activo).length, render: (t) => t.vehiculos.filter((v) => v.activo).length },
    { clave: "conductores", titulo: "Conductores", numerica: true, valor: (t) => t.conductores.filter((c) => c.activo).length, render: (t) => t.conductores.filter((c) => c.activo).length },
    { clave: "rutas", titulo: "Rutas", numerica: true, render: (t) => t.rutas },
    { clave: "clientes", titulo: "Clientes", numerica: true, render: (t) => t.clientes },
  ];
  // Orden y filtros de la tabla: se conservan al abrir una ficha y marcan el anterior y el siguiente.
  const tabla = useTabla(columnas, filtrados);

  return (
    <>
      <RutaFicha base="/transportistas" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaTransportista
            key={ficha.apertura}
            transportista={ficha.registro}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }}
            onCambio={cargar}
          />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Transportistas</h1>
            <div className="acciones-lista">
              <div className="segmentado" role="group" aria-label="Clase de transportista">
                {(["todos", ...TIPOS_TRANSPORTISTA.map((t) => t.valor)] as Filtro[]).map((f) => (
                  <button key={f} type="button" className={filtro === f ? "activo" : ""} aria-pressed={filtro === f} onClick={() => setFiltro(f)}>
                    {f === "todos" ? "Todos" : CORTO[f]} <span className="cuenta">{cuantos(f)}</span>
                  </button>
                ))}
              </div>
              <input className="buscador" type="search" aria-label="Buscar transportistas" placeholder="Buscar" value={busqueda}
                onChange={(e) => setBusqueda(e.target.value)} />
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                  {verBajas ? "Mostrando bajas" : "Incluir bajas"} <span className="cuenta">{bajas}</span>
                </button>
              )}
              <button className="btn small" onClick={() => abrir(null)}>+ Nuevo transportista</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {transportistas === null && !error && <p className="muted">Cargando…</p>}

          {transportistas && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["transportista", "transportistas"]}
                claveFila={(t) => t.id}
                onFila={(t) => abrir(t)}
                vacio={busqueda || filtro !== "todos" ? "Ninguno coincide con la búsqueda." : "Aún no hay transportistas. Da de alta el primero."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
