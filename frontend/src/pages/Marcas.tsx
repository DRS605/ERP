import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { claveNombre, type Marca } from "../lib/marcas";
import { FichaMarca } from "./FichaMarca";

/** Marcas de los artículos del grupo, con su fabricante y cuántos artículos lleva cada una. */
export function Marcas() {
  const toast = useToast();
  const [lista, setLista] = useState<Marca[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verBajas, setVerBajas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Marca[]>("/marcas").then((l) => setLista(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(lista, {
    cargar: (id) => api.get<Marca>(`/marcas/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const filas = useMemo(() => {
    const q = claveNombre(busqueda);
    return (lista ?? []).filter((x) => (verBajas || x.activa) && (!q || [x.nombre, x.sinonimos, x.fabricante].some((v) => claveNombre(v).includes(q))));
  }, [lista, busqueda, verBajas]);
  const bajas = (lista ?? []).filter((x) => !x.activa).length;

  const columnas: Columna<Marca>[] = [
    {
      clave: "nombre",
      titulo: "Marca",
      valor: (m) => m.nombre,
      render: (m) => (
        <>
          <strong>{m.nombre}</strong>
          {m.propia && <span className="pill marca-baja">Propia</span>}
          {!m.activa && <span className="pill err marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "sinonimos", titulo: "También", valor: (m) => m.sinonimos ?? "", render: (m) => m.sinonimos ?? "" },
    { clave: "fabricante", titulo: "Fabricante", filtro: "opciones", valor: (m) => m.fabricante ?? "", render: (m) => m.fabricante ?? "—" },
    { clave: "articulos", titulo: "Artículos", numerica: true, valor: (m) => m.articulos, render: (m) => m.articulos || "—" },
  ];
  const tabla = useTabla(columnas, filas);

  return (
    <>
      <RutaFicha base="/marcas" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaMarca
            key={ficha.apertura}
            marca={ficha.registro}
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
            <h1>Marcas</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar marcas" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                  {verBajas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{bajas}</span>
                </button>
              )}
              {sesion.tienePermiso("producto.gestionar") && <button className="btn small" onClick={() => abrir(null)}>+ Nueva marca</button>}
            </div>
          </div>

          {error && <p className="ayuda-error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}

          {lista && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["marca", "marcas"]}
                exportarComo="marcas"
                claveFila={(x) => x.id}
                onFila={(x) => abrir(x)}
                vacio={busqueda ? "Ninguna coincide con la búsqueda." : "No hay marcas."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
