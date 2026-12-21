import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { nombreAmbito, type TipoTercero } from "../lib/tiposTercero";
import { FichaTipoTercero } from "./FichaTipoTercero";

/**
 * Tipos de cliente/proveedor del grupo: a quién se aplica cada uno y cuántos clientes y proveedores lo llevan.
 * La ficha se abre a página completa (/tipos-tercero/{id}).
 */
export function TiposTercero() {
  const toast = useToast();
  const [tipos, setTipos] = useState<TipoTercero[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verInactivos, setVerInactivos] = useState(false);

  const cargar = useCallback(() => {
    api.get<TipoTercero[]>("/tipos-tercero").then((l) => setTipos(l ?? [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(tipos, {
    cargar: (id) => api.get<TipoTercero>(`/tipos-tercero/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const visibles = useMemo(() => (tipos ?? []).filter((t) => verInactivos || t.activo), [tipos, verInactivos]);
  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return visibles;
    return visibles.filter((t) => [t.codigo, t.nombre, t.observaciones].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [visibles, busqueda]);
  const inactivos = (tipos ?? []).filter((t) => !t.activo).length;

  const columnas: Columna<TipoTercero>[] = [
    { clave: "codigo", titulo: "Código", valor: (t) => t.codigo ?? "", render: (t) => (t.codigo ? <span className="mono">{t.codigo}</span> : "—") },
    {
      clave: "nombre",
      titulo: "Tipo",
      valor: (t) => t.nombre,
      render: (t) => (
        <>
          <strong>{t.nombre}</strong>
          {!t.activo && <span className="pill err marca-baja">Desactivado</span>}
        </>
      ),
    },
    { clave: "ambito", titulo: "Se aplica a", filtro: "opciones", valor: (t) => nombreAmbito(t.ambito), render: (t) => nombreAmbito(t.ambito) },
    { clave: "clientes", titulo: "Clientes", numerica: true, valor: (t) => t.clientes, render: (t) => (t.ambito === "Proveedor" ? "—" : t.clientes) },
    { clave: "proveedores", titulo: "Proveedores", numerica: true, valor: (t) => t.proveedores, render: (t) => (t.ambito === "Cliente" ? "—" : t.proveedores) },
  ];
  const tabla = useTabla(columnas, filtrados);

  return (
    <>
      <RutaFicha base="/tipos-tercero" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaTipoTercero
            key={ficha.apertura}
            tipo={ficha.registro}
            tipos={tipos ?? []}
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
            <h1>Tipos de cliente/proveedor</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar tipos" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(inactivos > 0 || verInactivos) && (
                <button type="button" className={verInactivos ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivos}
                  onClick={() => setVerInactivos((v) => !v)}>
                  {verInactivos ? "Mostrando desactivados" : "Incluir desactivados"} <span className="cuenta">{inactivos}</span>
                </button>
              )}
              <button className="btn small" onClick={() => abrir(null)}>+ Nuevo tipo</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {tipos === null && !error && <p className="muted">Cargando…</p>}

          {tipos && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["tipo", "tipos"]}
                exportarComo="tipos-tercero"
                claveFila={(t) => t.id}
                onFila={(t) => abrir(t)}
                vacio={busqueda ? "Ninguno coincide con la búsqueda." : "Aún no hay tipos. Crea el primero para clasificar clientes y proveedores."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
