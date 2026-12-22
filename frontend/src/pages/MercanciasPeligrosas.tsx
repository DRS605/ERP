import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidad } from "../lib/format";
import { normalizar } from "../lib/tabla";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { ImportarPeligrosas } from "../components/ImportarPeligrosas";
import { RutaFicha, useFichaDeLista, useIr } from "../lib/ruta";
import { nombreClase, nombrePeligrosa, nombreRegimen, unidadesMedida, type ArticuloPeligroso, type ArticulosPeligrosos, type ListaPeligrosas, type MercanciaPeligrosa } from "../lib/peligrosas";
import { FichaPeligrosa } from "./FichaPeligrosa";

type Vista = "uso" | "todas" | "articulos";
const VISTAS: { valor: Vista; nombre: string }[] = [{ valor: "uso", nombre: "En uso" }, { valor: "todas", nombre: "Todas" }, { valor: "articulos", nombre: "Artículos peligrosos" }];

/** La lista de mercancías peligrosas del ADR, y qué artículos lo son y qué les falta para poder transportarlos. */
export function MercanciasPeligrosas() {
  const toast = useToast();
  const ir = useIr();
  const [vista, setVista] = useState<Vista>("uso");
  const [busqueda, setBusqueda] = useState("");
  const [lista, setLista] = useState<ListaPeligrosas | null>(null);
  const [articulos, setArticulos] = useState<ArticulosPeligrosos | null>(null);
  const [error, setError] = useState("");
  const [importando, setImportando] = useState(false);
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  // Los artículos ya están todos aquí: buscarlos no vuelve a pedirlos.
  const texto = vista === "articulos" ? "" : busqueda.trim();

  const cargar = useCallback(() => {
    setError("");
    const falla = (e: Error) => setError(e.message);
    if (vista === "articulos") {
      api.get<ArticulosPeligrosos>("/mercancias-peligrosas/articulos").then((r) => setArticulos(r ?? { total: 0, articulos: [] })).catch(falla);
      return;
    }
    const consulta = new URLSearchParams({ ...(texto ? { texto } : {}), ...(vista === "uso" ? { soloEnUso: "true" } : {}) }).toString();
    api.get<ListaPeligrosas>(`/mercancias-peligrosas${consulta ? `?${consulta}` : ""}`).then((r) => setLista(r ?? { enMaestro: 0, total: 0, mercancias: [] })).catch(falla);
  }, [vista, texto]);
  useEffect(() => {
    const espera = setTimeout(cargar, texto ? 250 : 0);
    return () => clearTimeout(espera);
  }, [cargar, texto]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(lista?.mercancias ?? null, {
    cargar: (id) => api.get<MercanciaPeligrosa>(`/mercancias-peligrosas/${id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const tabla = useTabla(COLUMNAS, lista?.mercancias ?? []);

  const q = normalizar(busqueda.trim());
  const suyos = (articulos?.articulos ?? []).filter((a) => !q || [a.codigo, a.nombre, a.familia, nombrePeligrosa(a)].some((v) => normalizar(v ?? "").includes(q)));
  const tablaArticulos = useTabla(COLUMNAS_ARTICULOS, suyos);

  const sinNada = lista !== null && lista.enMaestro === 0;
  return (
    <>
      <RutaFicha base="/mercancias-peligrosas" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaPeligrosa key={ficha.apertura} mercancia={ficha.registro} pestana={ficha.consulta.get("pestana") ?? undefined} onCerrar={cerrar}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Mercancías peligrosas</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label={vista === "articulos" ? "Buscar artículos" : "Buscar mercancías peligrosas"} placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {puedeEditar && <button className="btn small secondary" onClick={() => setImportando(true)}>Importar</button>}
              {puedeEditar && <button className="btn small" onClick={() => abrir(null)}>+ Nueva mercancía</button>}
            </div>
          </div>
          <div className="segmentado separado" role="group" aria-label="Qué se ve">
            {VISTAS.map((v) => <button key={v.valor} type="button" className={vista === v.valor ? "activo" : ""} aria-pressed={vista === v.valor} onClick={() => setVista(v.valor)}>{v.nombre}</button>)}
          </div>

          {error && <p className="ayuda-error" role="alert">{error}</p>}
          {!error && (vista === "articulos" ? articulos : lista) === null && <p className="muted">Cargando…</p>}

          {vista !== "articulos" && lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["mercancía", "mercancías"]} exportarComo="mercancias-peligrosas" claveFila={(m) => m.id} onFila={(m) => abrir(m)}
                vacio={busqueda ? "Ninguna coincide con la búsqueda." : sinNada ? "No hay ninguna: importa la lista del ADR o da de alta las que uses." : "Ningún artículo es mercancía peligrosa."} />
              {lista.total > lista.mercancias.length && <p className="nota-lista">Se muestran las {cantidad(lista.mercancias.length)} primeras de {cantidad(lista.total)}. Búscalas por su número ONU o por palabras de la designación.</p>}
            </div>
          )}
          {vista === "articulos" && articulos && (
            <div className="tarjeta-lista">
              <DataTable tabla={tablaArticulos} nombres={["artículo", "artículos"]} exportarComo="articulos-peligrosos" claveFila={(a) => a.id} onFila={(a) => ir?.(`/productos/${a.id}?pestana=unidades`)}
                vacio={busqueda ? "Ninguno coincide con la búsqueda." : "Ningún artículo es mercancía peligrosa."} />
              {articulos.total > articulos.articulos.length && <p className="nota-lista">Se muestran los {cantidad(articulos.articulos.length)} primeros de {cantidad(articulos.total)}.</p>}
            </div>
          )}
        </div>
      )}
      {importando && (
        <ImportarPeligrosas onCerrar={() => setImportando(false)}
          onImportadas={(mensaje) => {
            setImportando(false);
            toast(mensaje, "ok");
            cargar();
          }} />
      )}
    </>
  );
}

const COLUMNAS: Columna<MercanciaPeligrosa>[] = [
  {
    clave: "onu", titulo: "Nº ONU", valor: (m) => m.numeroOnu,
    render: (m) => <><strong className="mono codigo-mercancia">UN {m.numeroOnu}</strong>{!m.activa && <span className="pill err marca-baja">De baja</span>}</>,
  },
  { clave: "designacion", titulo: "Designación", valor: (m) => m.designacion, render: (m) => <span className="descripcion-mercancia" title={m.designacion}><span>{m.designacion}</span></span> },
  { clave: "clase", titulo: "Clase", filtro: "opciones", valor: (m) => `${m.clase} · ${nombreClase(m.clase)}`, render: (m) => <span title={nombreClase(m.clase)}>{m.clase}</span> },
  { clave: "grupo", titulo: "Grupo de embalaje", filtro: "opciones", valor: (m) => m.grupoEmbalaje ?? "", render: (m) => m.grupoEmbalaje ?? "—" },
  { clave: "categoria", titulo: "Categoría de transporte", numerica: true, valor: (m) => m.categoriaTransporte, render: (m) => m.categoriaTransporte ?? "—" },
  { clave: "tunel", titulo: "Túneles", filtro: "opciones", valor: (m) => m.codigoTunel ?? "", render: (m) => m.codigoTunel ?? "—" },
  { clave: "limitada", titulo: "Cantidad limitada", valor: (m) => m.cantidadLimitada ?? "", render: (m) => (m.cantidadLimitada === "0" ? "No se admite" : m.cantidadLimitada ?? "—") },
  { clave: "articulos", titulo: "Artículos", numerica: true, valor: (m) => m.articulos, render: (m) => m.articulos || "—" },
];

const COLUMNAS_ARTICULOS: Columna<ArticuloPeligroso>[] = [
  { clave: "codigo", titulo: "Código", valor: (a) => a.codigo ?? "", render: (a) => <span className="mono">{a.codigo ?? "—"}</span> },
  { clave: "nombre", titulo: "Artículo", valor: (a) => a.nombre, render: (a) => <strong>{a.nombre}</strong> },
  { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (a) => a.familia ?? "", render: (a) => a.familia ?? "—" },
  { clave: "onu", titulo: "Nº ONU", valor: (a) => nombrePeligrosa(a), render: (a) => <span className="mono codigo-mercancia">{nombrePeligrosa(a)}</span> },
  { clave: "regimen", titulo: "Transporte", filtro: "opciones", valor: (a) => nombreRegimen(a.regimen), render: (a) => nombreRegimen(a.regimen) },
  { clave: "cantidad", titulo: "Por unidad", numerica: true, valor: (a) => a.cantidad, render: (a) => (a.cantidad === null ? "—" : `${cantidad(a.cantidad)} ${unidadesMedida(a.medida)} por ${a.unidad}`) },
  { clave: "faltan", titulo: "Le falta", valor: (a) => a.faltan.join(", "), render: (a) => (a.faltan.length ? <span className="mal">{a.faltan.join(", ")}</span> : <span className="pill ok">Nada</span>) },
];
