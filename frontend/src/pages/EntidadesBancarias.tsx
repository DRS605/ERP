import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import type { EntidadBancaria } from "../lib/entidadesBancarias";
import { FichaEntidadBancaria } from "./FichaEntidadBancaria";

/**
 * Maestro de entidades bancarias del grupo: la lista estándar de bancos españoles y las que da de alta el grupo (cajas
 * que faltan, bancos extranjeros), con cuántas cuentas de terceros hay en cada una. Lo que diga aquí es lo que proponen
 * la pestaña Bancos de las fichas y las cuentas de la empresa al teclear un IBAN.
 */
export function EntidadesBancarias() {
  const toast = useToast();
  const [entidades, setEntidades] = useState<EntidadBancaria[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);

  const cargar = useCallback(() => {
    api.get<EntidadBancaria[]>("/entidades-bancarias").then((l) => setEntidades(l ?? [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(entidades, {
    cargar: (id) => api.get<EntidadBancaria>(`/entidades-bancarias/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const visibles = useMemo(() => (entidades ?? []).filter((e) => verInactivas || e.activa), [entidades, verInactivas]);
  const filtradas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return visibles;
    return visibles.filter((e) => [e.codigo, e.nombre, e.bic, e.paisNombre, e.pais].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [visibles, busqueda]);
  const inactivas = (entidades ?? []).filter((e) => !e.activa).length;

  const columnas: Columna<EntidadBancaria>[] = [
    { clave: "pais", titulo: "País", filtro: "opciones", valor: (e) => e.paisNombre, render: (e) => e.paisNombre },
    { clave: "codigo", titulo: "Código", valor: (e) => e.codigo ?? "", render: (e) => (e.codigo ? <span className="mono">{e.codigo}</span> : "—") },
    {
      clave: "nombre",
      titulo: "Entidad",
      valor: (e) => e.nombre,
      render: (e) => (
        <>
          <strong>{e.nombre}</strong>
          {!e.activa && <span className="pill err marca-baja">De baja</span>}
          {e.cambiadaRespectoDeLaLista && <span className="pill warn marca-baja" title={`En la lista: ${e.nombreEstandar ?? ""} ${e.bicEstandar ?? ""}`}>Cambiada</span>}
        </>
      ),
    },
    { clave: "bic", titulo: "BIC", valor: (e) => e.bic ?? "", render: (e) => (e.bic ? <span className="mono">{e.bic}</span> : "—") },
    { clave: "origen", titulo: "Origen", filtro: "opciones", valor: (e) => (e.estandar ? "Lista estándar" : "Del grupo"), render: (e) => (e.estandar ? "Lista estándar" : "Del grupo") },
    { clave: "cuentas", titulo: "Cuentas", numerica: true, valor: (e) => e.cuentas, render: (e) => e.cuentas || "—" },
  ];
  const tabla = useTabla(columnas, filtradas);

  return (
    <>
      <RutaFicha base="/entidades-bancarias" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaEntidadBancaria
            key={ficha.apertura}
            entidad={ficha.registro}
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
            <h1>Entidades bancarias</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar entidades" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(inactivas > 0 || verInactivas) && (
                <button type="button" className={verInactivas ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivas}
                  onClick={() => setVerInactivas((v) => !v)}>
                  {verInactivas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{inactivas}</span>
                </button>
              )}
              <button className="btn small" onClick={() => abrir(null)}>+ Nueva entidad</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {entidades === null && !error && <p className="muted">Cargando…</p>}

          {entidades && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["entidad", "entidades"]}
                exportarComo="entidades-bancarias"
                claveFila={(e) => e.id}
                onFila={(e) => abrir(e)}
                vacio={busqueda ? "Ninguna coincide con la búsqueda." : "No hay entidades bancarias."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
