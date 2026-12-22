import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista, useIr } from "../lib/ruta";
import { nombreTipo, resumen, type Caracteristica } from "../lib/caracteristicas";
import { normalizar } from "../lib/tabla";
import { FichaCaracteristica } from "./FichaCaracteristica";

/**
 * Características de los artículos (Color, Calibre, Certificado…): de qué tipo es cada una, sus valores y en cuántas familias
 * y artículos se usa. Las llevan las familias, se rellenan en la ficha del artículo y distinguen a las variantes.
 */
export function Caracteristicas() {
  const toast = useToast();
  const ir = useIr();
  const [lista, setLista] = useState<Caracteristica[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Caracteristica[]>("/caracteristicas").then((l) => setLista(l ?? [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(lista, {
    cargar: (id) => api.get<Caracteristica>(`/caracteristicas/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const filtradas = useMemo(() => {
    const q = normalizar(busqueda.trim());
    return (lista ?? []).filter((c) => (verInactivas || c.activa) && (!q || [c.nombre, ...(c.valores ?? [])].some((v) => normalizar(v).includes(q))));
  }, [lista, busqueda, verInactivas]);
  const inactivas = (lista ?? []).filter((c) => !c.activa).length;

  const columnas: Columna<Caracteristica>[] = [
    {
      clave: "nombre", titulo: "Característica", valor: (c) => c.nombre,
      render: (c) => (
        <>
          <strong>{c.nombre}</strong>
          {!c.activa && <span className="pill err marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", valor: (c) => nombreTipo(c.tipo), render: (c) => nombreTipo(c.tipo) },
    { clave: "valores", titulo: "Valores", valor: resumen, render: (c) => <span className="texto-largo">{resumen(c)}</span> },
    { clave: "familias", titulo: "Familias", numerica: true, valor: (c) => c.familias, render: (c) => c.familias || "—" },
    { clave: "articulos", titulo: "Artículos", numerica: true, valor: (c) => c.articulos, render: (c) => c.articulos || "—" },
  ];
  const tabla = useTabla(columnas, filtradas);

  return (
    <>
      <RutaFicha base="/caracteristicas" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaCaracteristica
            key={ficha.apertura}
            caracteristica={ficha.registro}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onAbrirArticulo={ir && ((id) => ir(`/productos/${id}?pestana=caracteristicas`))}
            onAbrirFamilia={ir && ((id) => ir(`/familias/${id}?pestana=caracteristicas`))}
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
            <h1>Características</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar características" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(inactivas > 0 || verInactivas) && (
                <button type="button" className={verInactivas ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivas} onClick={() => setVerInactivas((v) => !v)}>
                  {verInactivas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{inactivas}</span>
                </button>
              )}
              {sesion.tienePermiso("producto.gestionar") && <button className="btn small" onClick={() => abrir(null)}>+ Nueva característica</button>}
            </div>
          </div>

          {error && <p className="ayuda-error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}

          {lista && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["característica", "características"]}
                exportarComo="caracteristicas"
                claveFila={(c) => c.id}
                onFila={(c) => abrir(c)}
                vacio={busqueda ? "Ninguna coincide con la búsqueda." : "Aún no hay características."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
