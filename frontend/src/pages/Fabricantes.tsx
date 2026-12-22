import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { nombreDePais } from "../lib/paises";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { claveNombre, type Fabricante } from "../lib/marcas";
import { FichaFabricante } from "./FichaFabricante";


/** Fabricantes de los artículos del grupo, con sus marcas y los datos que les faltan para vender a distancia. */
export function Fabricantes() {
  const toast = useToast();
  const [lista, setLista] = useState<Fabricante[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verBajas, setVerBajas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Fabricante[]>("/fabricantes").then((l) => setLista(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(lista, {
    cargar: (id) => api.get<Fabricante>(`/fabricantes/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const filas = useMemo(() => {
    const q = claveNombre(busqueda);
    return (lista ?? []).filter((x) => (verBajas || x.activo) && (!q || [x.nombre, x.sinonimos, x.nif, x.poblacion, x.marcas.join(" ")].some((v) => claveNombre(v).includes(q))));
  }, [lista, busqueda, verBajas]);
  const bajas = (lista ?? []).filter((x) => !x.activo).length;

  const columnas: Columna<Fabricante>[] = [
    {
      clave: "nombre",
      titulo: "Fabricante",
      valor: (f) => f.nombre,
      render: (f) => (
        <>
          <strong>{f.nombre}</strong>
          {!f.activo && <span className="pill err marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "marcas", titulo: "Marcas", valor: (f) => f.marcas.join(", "), render: (f) => f.marcas.join(", ") },
    { clave: "poblacion", titulo: "Población", valor: (f) => f.poblacion ?? "", render: (f) => f.poblacion ?? "" },
    { clave: "pais", titulo: "País", filtro: "opciones", valor: (f) => nombreDePais(f.pais), render: (f) => nombreDePais(f.pais) },
    { clave: "contacto", titulo: "Contacto", valor: (f) => f.email ?? f.web ?? f.telefono ?? "", render: (f) => f.email ?? f.web ?? f.telefono ?? "" },
    { clave: "faltan", titulo: "Datos que faltan", valor: (f) => f.datosPendientes.join(", "), render: (f) => f.datosPendientes.join(", ") },
    { clave: "articulos", titulo: "Artículos", numerica: true, valor: (f) => f.articulos, render: (f) => f.articulos || "—" },
  ];
  const tabla = useTabla(columnas, filas);

  return (
    <>
      <RutaFicha base="/fabricantes" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaFabricante
            key={ficha.apertura}
            fabricante={ficha.registro}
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
            <h1>Fabricantes</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar fabricantes" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                  {verBajas ? "Mostrando los de baja" : "Incluir los de baja"} <span className="cuenta">{bajas}</span>
                </button>
              )}
              {sesion.tienePermiso("producto.gestionar") && <button className="btn small" onClick={() => abrir(null)}>+ Nuevo fabricante</button>}
            </div>
          </div>

          {error && <p className="ayuda-error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}

          {lista && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["fabricante", "fabricantes"]}
                exportarComo="fabricantes"
                claveFila={(x) => x.id}
                onFila={(x) => abrir(x)}
                vacio={busqueda ? "Ninguno coincide con la búsqueda." : "No hay fabricantes."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
