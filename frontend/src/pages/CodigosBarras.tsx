import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../lib/cliente";
import {
  claveCodigo, consultaCodigos, filtrosCodigosIniciales, hayFiltrosCodigos, SITUACIONES_CODIGOS, type CodigoLista, type CodigosDeBarras, type FiltrosCodigos,
} from "../lib/codigosBarrasInforme";
import { nombreTipoCodigo } from "../lib/codigosBarras";
import type { EtiquetaPedida } from "../lib/etiquetas";
import type { Familia } from "../lib/familias";
import { descargarListado, SIN_ASIGNAR } from "../lib/listadoTerceros";
import { useMarcas } from "../lib/marcas";
import { sesion } from "../lib/sesion";
import { cantidadCon, mismaUnidad } from "../lib/unidades";
import { DataTable, type Columna } from "../components/DataTable";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => [] as T[]);

/**
 * Códigos de barras (A8c): qué código lleva cada artículo y cada caja, los que no tienen y los que tienen mal el dígito de control. Se
 * imprime, se lleva a Excel y de los elegidos se sacan etiquetas.
 */
export function CodigosBarras() {
  const navegar = useNavigate();
  const [f, setF] = useState<FiltrosCodigos>(filtrosCodigosIniciales);
  const [datos, setDatos] = useState<CodigosDeBarras | null>(null);
  const [error, setError] = useState("");
  const [familias, setFamilias] = useState<Familia[]>([]);
  const marcas = (useMarcas() ?? []).filter((m) => m.articulos > 0);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [etiquetar, setEtiquetar] = useState<EtiquetaPedida[] | null>(null);
  const [ocupado, setOcupado] = useState<"pdf" | "csv" | null>(null);
  const exporta = sesion.tienePermiso("datos.exportar");
  const consulta = consultaCodigos(f);

  useEffect(() => {
    let vivo = true;
    void lista<Familia>("/familias").then((l) => vivo && setFamilias(l));
    return () => {
      vivo = false;
    };
  }, []);

  useEffect(() => {
    let vivo = true;
    const espera = setTimeout(() => {
      api.get<CodigosDeBarras>(`/informes/codigos-barras${consulta}`)
        .then((r) => {
          if (!vivo) return;
          setDatos(r ?? null);
          setError("");
        })
        .catch((e: Error) => {
          if (!vivo) return;
          setDatos(null);
          setError(e.message || "No se pudieron cargar los códigos.");
        });
    }, 250);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [consulta]);

  const cambiar = (cambios: Partial<FiltrosCodigos>) => setF((x) => ({ ...x, ...cambios }));
  const codigos = datos?.codigos ?? [];
  const marcados = codigos.filter((c) => elegidos.has(claveCodigo(c)));

  async function descargar(formato: "pdf" | "csv") {
    setOcupado(formato);
    setError("");
    try {
      await descargarListado(`/informes/codigos-barras/${formato}${consulta}`, `codigos-de-barras-${(datos?.dia ?? "").replace(/-/g, "")}.${formato}`);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : formato === "csv" ? "No se pudieron exportar los códigos." : "No se pudo generar el PDF.");
    } finally {
      setOcupado(null);
    }
  }

  // Un artículo con dos códigos en la misma unidad lleva una etiqueta, no dos.
  const pedidas = () => [...new Map(marcados.map((c) => [`${c.productoId}|${c.unidad}`, { productoId: c.productoId, unidad: c.unidad }])).values()];

  const columnas: Columna<CodigoLista>[] = [
    {
      clave: "elegir",
      titulo: "",
      cabecera: (visibles) => <MarcaFilas claves={visibles.map(claveCodigo)} elegidos={elegidos} onMarcar={(c, m) => setElegidos((antes) => marcarFilas(antes, c, m))} etiqueta="Elegir todos" />,
      render: (c) => (
        <span onClick={(e) => e.stopPropagation()}>
          <MarcaFilas claves={[claveCodigo(c)]} elegidos={elegidos} onMarcar={(l, m) => setElegidos((antes) => marcarFilas(antes, l, m))} etiqueta={`Elegir ${c.articulo}, ${c.unidad}`} />
        </span>
      ),
    },
    { clave: "referencia", titulo: "Código", valor: (c) => c.referencia ?? "", render: (c) => <span className="mono">{c.referencia}</span> },
    {
      clave: "articulo", titulo: "Artículo", valor: (c) => c.articulo,
      render: (c) => <><strong>{c.articulo}</strong>{!c.activo && <span className="pill err marca-baja">De baja</span>}</>,
    },
    { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (c) => c.familia ?? "", render: (c) => c.familia ?? "—" },
    { clave: "unidad", titulo: "Unidad", filtro: "opciones", valor: (c) => c.unidad, render: (c) => (mismaUnidad(c.unidad, c.unidadBase) ? c.unidad : `${c.unidad} de ${cantidadCon(c.factor, c.unidadBase)}`) },
    {
      clave: "codigo", titulo: "Código de barras", valor: (c) => c.codigo ?? "",
      render: (c) => (c.codigo ? <><span className="mono">{c.codigo}</span>{c.principal && <span className="pill marca-baja">Principal</span>}{c.revisar && <span className="pill err marca-baja" title="Su dígito de control no cuadra">Revisar</span>}</> : <span className="mal">No tiene</span>),
    },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", valor: (c) => (c.tipo ? nombreTipoCodigo(c.tipo) : ""), render: (c) => (c.tipo ? nombreTipoCodigo(c.tipo) : "") },
  ];

  return (
    <div className="precios-compra">
      <div className="cabecera-lista">
        <h1>Códigos de barras</h1>
        <div className="acciones-lista">
          {exporta && <button type="button" className="btn secondary" onClick={() => void descargar("csv")} disabled={codigos.length === 0 || ocupado !== null}>{ocupado === "csv" ? "Exportando…" : "Exportar CSV"}</button>}
          <button type="button" className="btn" onClick={() => void descargar("pdf")} disabled={codigos.length === 0 || ocupado !== null}>{ocupado === "pdf" ? "Generando…" : "Imprimir"}</button>
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros de los códigos">
        <div className="rejilla-filtros">
          <div className="campo">
            <label htmlFor="cb_texto">Artículo o código</label>
            <input id="cb_texto" type="search" placeholder="Buscar" value={f.texto} onChange={(e) => cambiar({ texto: e.target.value })} />
          </div>
          <div className="campo">
            <label htmlFor="cb_familia">Familia</label>
            <select id="cb_familia" value={f.familia} onChange={(e) => cambiar({ familia: e.target.value })}>
              <option value="">Todas</option>
              <option value={SIN_ASIGNAR}>Sin familia</option>
              {familias.map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
            </select>
          </div>
          {marcas.length > 0 && (
            <div className="campo">
              <label htmlFor="cb_marca">Marca</label>
              <select id="cb_marca" value={f.marca} onChange={(e) => cambiar({ marca: e.target.value })}>
                <option value="">Todas</option>
                {marcas.map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
              </select>
            </div>
          )}
        </div>
        <div className="opciones-riesgo">
          <div className="segmentado situaciones-precio" role="group" aria-label="Situación">
            {SITUACIONES_CODIGOS.map((s) => (
              <button key={s.valor} type="button" className={f.situacion === s.valor ? "activo" : ""} aria-pressed={f.situacion === s.valor} onClick={() => cambiar({ situacion: s.valor })}>
                {s.nombre}{datos && <> <span className="cuenta">{s.cuantos(datos.resumen)}</span></>}
              </button>
            ))}
          </div>
          <label className="casilla"><input type="checkbox" checked={f.inactivos} onChange={(e) => cambiar({ inactivos: e.target.checked })} />También los de baja</label>
          {hayFiltrosCodigos(f) && <button type="button" className="btn small ghost" onClick={() => setF(filtrosCodigosIniciales)}>Quitar filtros</button>}
        </div>
      </section>

      {error && <p className="aviso error" role="alert">{error}</p>}
      {!datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {marcados.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con los elegidos">
          <strong>{marcados.length === 1 ? "1 elegido" : `${marcados.length} elegidos`}</strong>
          <button type="button" className="btn small" onClick={() => setEtiquetar(pedidas())}>Imprimir etiquetas</button>
          <button type="button" className="btn small terciario" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
        </div>
      )}
      {datos && (
        <div className="tarjeta-lista">
          <DataTable columnas={columnas} filas={codigos} nombres={["línea", "líneas"]} claveFila={claveCodigo} onFila={(c) => navegar(`/productos/${c.productoId}?pestana=unidades`)}
            vacio={hayFiltrosCodigos(f) ? "Ninguno cumple los filtros." : "Aún no hay artículos."} />
        </div>
      )}
      {etiquetar && <EtiquetasArticulos ids={[...new Set(etiquetar.map((p) => p.productoId))]} pedidas={etiquetar} onCerrar={() => setEtiquetar(null)} />}
    </div>
  );
}
