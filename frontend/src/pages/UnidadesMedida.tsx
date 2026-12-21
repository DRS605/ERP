import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { nombreMagnitud, referenciaMagnitud, type UnidadMedida } from "../lib/unidades";
import { cantidad } from "../lib/format";
import { FichaUnidadMedida } from "./FichaUnidadMedida";

/**
 * Maestro de unidades de medida del grupo: la lista estándar (con su código EDI) y las propias, con cuántos artículos
 * usan cada una. Es la lista que ofrece la ficha del artículo y la que reconoce lo que traen los ficheros («Uds», «cj»).
 */
export function UnidadesMedida() {
  const toast = useToast();
  const [unidades, setUnidades] = useState<UnidadMedida[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);

  const cargar = useCallback(() => {
    api.get<UnidadMedida[]>("/unidades-medida").then((l) => setUnidades(l ?? [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(unidades, {
    cargar: (id) => api.get<UnidadMedida>(`/unidades-medida/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const visibles = useMemo(() => (unidades ?? []).filter((u) => verInactivas || u.activa), [unidades, verInactivas]);
  const filtradas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return visibles;
    return visibles.filter((u) => [u.codigo, u.nombre, u.plural, u.sinonimos, u.codigoEdi].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [visibles, busqueda]);
  const inactivas = (unidades ?? []).filter((u) => !u.activa).length;

  const columnas: Columna<UnidadMedida>[] = [
    { clave: "magnitud", titulo: "Mide", filtro: "opciones", valor: (u) => nombreMagnitud(u.magnitud), render: (u) => nombreMagnitud(u.magnitud) },
    { clave: "codigo", titulo: "Código", valor: (u) => u.codigo, render: (u) => <strong className="mono">{u.codigo}</strong> },
    {
      clave: "nombre",
      titulo: "Unidad",
      valor: (u) => u.nombre,
      render: (u) => (
        <>
          {u.nombre}
          {u.porDefecto && <span className="pill marca-baja">De los artículos nuevos</span>}
          {!u.activa && <span className="pill err marca-baja">De baja</span>}
          {u.cambiadaRespectoDeLaLista && <span className="pill warn marca-baja">Cambiada</span>}
        </>
      ),
    },
    { clave: "sinonimos", titulo: "También", valor: (u) => u.sinonimos ?? "", render: (u) => u.sinonimos ?? "" },
    {
      clave: "equivalencia", titulo: "Equivale a", numerica: true, valor: (u) => u.equivalencia ?? "",
      render: (u) => (u.equivalencia === null || u.equivalencia === 1 ? "" : `${cantidad(u.equivalencia)} ${referenciaMagnitud(u.magnitud)}`),
    },
    { clave: "edi", titulo: "EDI", valor: (u) => u.codigoEdi ?? "", render: (u) => <span className="mono">{u.codigoEdi ?? ""}</span> },
    { clave: "origen", titulo: "Origen", filtro: "opciones", valor: (u) => (u.estandar ? "Lista estándar" : "Propia"), render: (u) => (u.estandar ? "Lista estándar" : "Propia") },
    { clave: "articulos", titulo: "Artículos", numerica: true, valor: (u) => u.articulos, render: (u) => u.articulos || "—" },
  ];
  const tabla = useTabla(columnas, filtradas);

  return (
    <>
      <RutaFicha base="/unidades-medida" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaUnidadMedida
            key={ficha.apertura}
            unidad={ficha.registro}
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
            <h1>Unidades de medida</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar unidades" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(inactivas > 0 || verInactivas) && (
                <button type="button" className={verInactivas ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivas}
                  onClick={() => setVerInactivas((v) => !v)}>
                  {verInactivas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{inactivas}</span>
                </button>
              )}
              {sesion.tienePermiso("producto.gestionar") && <button className="btn small" onClick={() => abrir(null)}>+ Nueva unidad</button>}
            </div>
          </div>

          {error && <p className="ayuda-error" role="alert">{error}</p>}
          {unidades === null && !error && <p className="muted">Cargando…</p>}

          {unidades && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["unidad", "unidades"]}
                exportarComo="unidades-medida"
                claveFila={(u) => u.id}
                onFila={(u) => abrir(u)}
                vacio={busqueda ? "Ninguna coincide con la búsqueda." : "No hay unidades de medida."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
