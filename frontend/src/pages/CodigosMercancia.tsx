import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidad, fecha } from "../lib/format";
import { normalizar } from "../lib/tabla";
import { nombreDePais } from "../lib/paises";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { DescripcionMercancia } from "../components/DescripcionMercancia";
import { ImportarMercancias } from "../components/ImportarMercancias";
import { RutaFicha, useFichaDeLista, useIr } from "../lib/ruta";
import { codigoConEspacios, type ArticuloMercancia, type ArticulosMercancia, type CodigoMercancia, type ListaMercancias } from "../lib/mercancias";
import { FichaMercancia } from "./FichaMercancia";

type Vista = "uso" | "todos" | "incompletos";
const VISTAS: { valor: Vista; nombre: string }[] = [{ valor: "uso", nombre: "En uso" }, { valor: "todos", nombre: "Todos" }, { valor: "incompletos", nombre: "Artículos incompletos" }];

/** Códigos con los que se declaran los artículos en Intrastat y en la aduana, y a qué artículos les falta algo para poder declararlos. */
export function CodigosMercancia() {
  const toast = useToast();
  const ir = useIr();
  const [vista, setVista] = useState<Vista>("uso");
  const [busqueda, setBusqueda] = useState("");
  const [lista, setLista] = useState<ListaMercancias | null>(null);
  const [incompletos, setIncompletos] = useState<ArticulosMercancia | null>(null);
  const [error, setError] = useState("");
  const [importando, setImportando] = useState(false);
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  // Los incompletos ya están todos aquí: buscarlos no vuelve a pedirlos.
  const texto = vista === "incompletos" ? "" : busqueda.trim();

  const cargar = useCallback(() => {
    setError("");
    const falla = (e: Error) => setError(e.message);
    if (vista === "incompletos") {
      api.get<ArticulosMercancia>("/codigos-mercancia/incompletos").then((r) => setIncompletos(r ?? { total: 0, articulos: [] })).catch(falla);
      return;
    }
    const consulta = new URLSearchParams({ ...(texto ? { texto } : {}), ...(vista === "uso" ? { soloEnUso: "true" } : {}) }).toString();
    api.get<ListaMercancias>(`/codigos-mercancia${consulta ? `?${consulta}` : ""}`).then((r) => setLista(r ?? { enMaestro: 0, total: 0, codigos: [] })).catch(falla);
  }, [vista, texto]);
  useEffect(() => {
    const espera = setTimeout(cargar, texto ? 250 : 0);
    return () => clearTimeout(espera);
  }, [cargar, texto]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(lista?.codigos ?? null, {
    cargar: (id) => api.get<CodigoMercancia>(`/codigos-mercancia/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const columnas: Columna<CodigoMercancia>[] = [
    {
      clave: "codigo", titulo: "Código", valor: (c) => c.codigo,
      render: (c) => <><strong className="mono codigo-mercancia">{codigoConEspacios(c.codigo)}</strong>{c.caducado && <span className="pill err marca-baja">Caducado</span>}</>,
    },
    { clave: "descripcion", titulo: "Descripción", valor: (c) => c.descripcion ?? "", render: (c) => <DescripcionMercancia texto={c.descripcion} /> },
    { clave: "unidad", titulo: "Unidad suplementaria", filtro: "opciones", valor: (c) => c.unidadSuplementaria ?? "", render: (c) => c.unidadSuplementaria ?? "—" },
    { clave: "hasta", titulo: "Vale hasta", valor: (c) => c.vigenteHasta ?? "", render: (c) => (c.vigenteHasta ? fecha(c.vigenteHasta) : "—") },
    { clave: "familias", titulo: "Familias", numerica: true, valor: (c) => c.familias, render: (c) => c.familias || "—" },
    { clave: "articulos", titulo: "Artículos", numerica: true, valor: (c) => c.articulos, render: (c) => c.articulos || "—" },
  ];
  const tabla = useTabla(columnas, lista?.codigos ?? []);

  const q = normalizar(busqueda.trim());
  const faltan = (incompletos?.articulos ?? []).filter((a) => !q || [a.codigo, a.nombre, a.familia].some((v) => normalizar(v ?? "").includes(q)));
  const tablaFaltan = useTabla(COLUMNAS_INCOMPLETOS, faltan);

  const sinNada = lista !== null && lista.enMaestro === 0;
  return (
    <>
      <RutaFicha base="/codigos-mercancia" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaMercancia key={ficha.apertura} mercancia={ficha.registro} pestana={ficha.consulta.get("pestana") ?? undefined} onCerrar={cerrar}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Códigos de mercancía</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label={vista === "incompletos" ? "Buscar artículos" : "Buscar códigos"} placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {puedeEditar && <button className="btn small secondary" onClick={() => setImportando(true)}>Importar</button>}
              {puedeEditar && <button className="btn small" onClick={() => abrir(null)}>+ Nuevo código</button>}
            </div>
          </div>
          <div className="segmentado separado" role="group" aria-label="Qué se ve">
            {VISTAS.map((v) => <button key={v.valor} type="button" className={vista === v.valor ? "activo" : ""} aria-pressed={vista === v.valor} onClick={() => setVista(v.valor)}>{v.nombre}</button>)}
          </div>

          {error && <p className="ayuda-error" role="alert">{error}</p>}
          {!error && (vista === "incompletos" ? incompletos : lista) === null && <p className="muted">Cargando…</p>}

          {vista !== "incompletos" && lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["código", "códigos"]} exportarComo="codigos-mercancia" claveFila={(c) => c.id} onFila={(c) => abrir(c)}
                vacio={busqueda ? "Ninguno coincide con la búsqueda." : sinNada ? "No hay códigos: importa la nomenclatura o da de alta los que uses." : "Ningún artículo ni ninguna familia lleva código de mercancía."} />
              {lista.total > lista.codigos.length && <p className="nota-lista">Se muestran los {cantidad(lista.codigos.length)} primeros de {cantidad(lista.total)}. Búscalos por sus cifras o por palabras de la descripción.</p>}
            </div>
          )}
          {vista === "incompletos" && incompletos && (
            <div className="tarjeta-lista">
              <DataTable tabla={tablaFaltan} nombres={["artículo", "artículos"]} exportarComo="articulos-sin-datos-intrastat" claveFila={(a) => a.id} onFila={(a) => ir?.(`/productos/${a.id}?pestana=unidades`)}
                vacio={busqueda ? "Ninguno coincide con la búsqueda." : "A ningún artículo le falta nada para declararlo."} />
              {incompletos.total > incompletos.articulos.length && <p className="nota-lista">Se muestran los {cantidad(incompletos.articulos.length)} primeros de {cantidad(incompletos.total)}.</p>}
            </div>
          )}
        </div>
      )}
      {importando && (
        <ImportarMercancias onCerrar={() => setImportando(false)}
          onImportados={(mensaje) => {
            setImportando(false);
            toast(mensaje, "ok");
            cargar();
          }} />
      )}
    </>
  );
}

const COLUMNAS_INCOMPLETOS: Columna<ArticuloMercancia>[] = [
  { clave: "codigo", titulo: "Código", valor: (a) => a.codigo ?? "", render: (a) => <span className="mono">{a.codigo ?? "—"}</span> },
  { clave: "nombre", titulo: "Artículo", valor: (a) => a.nombre, render: (a) => <strong>{a.nombre}</strong> },
  { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (a) => a.familia ?? "", render: (a) => a.familia ?? "—" },
  { clave: "mercancia", titulo: "Código de mercancía", valor: (a) => a.codigoMercancia ?? "", render: (a) => <span className="mono">{codigoConEspacios(a.codigoMercancia) || "—"}</span> },
  { clave: "peso", titulo: "Peso neto (kg)", numerica: true, valor: (a) => a.pesoNeto, render: (a) => (a.pesoNeto === null ? "—" : cantidad(a.pesoNeto)) },
  { clave: "origen", titulo: "Origen", filtro: "opciones", valor: (a) => nombreDePais(a.paisOrigen), render: (a) => nombreDePais(a.paisOrigen) || "—" },
  { clave: "faltan", titulo: "Le falta", valor: (a) => a.faltan.join(", "), render: (a) => a.faltan.join(", ") },
];
