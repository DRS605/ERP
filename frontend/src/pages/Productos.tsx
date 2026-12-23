import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { cantidad, eurPrecio } from "../lib/format";
import { esIgic } from "../lib/impuestos";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista, useIr } from "../lib/ruta";
import { llevaStock, CLASES_ARTICULO, margen, nombreClase, type Articulo, type ClaseArticulo, type FamiliaArticulo, type PaginaArticulos } from "../lib/articulos";
import { conUnidad, type ArticuloConCaracteristica, type Caracteristica } from "../lib/caracteristicas";
import { FiltroCaracteristicas, type FiltroCaracteristica } from "../components/FiltroCaracteristicas";
import { useFabricantes, useMarcas } from "../lib/marcas";
import { cuantosArticulos, resumenFichas, type AlcancesArticulos, type ResultadoFichas, type SeleccionArticulos } from "../lib/fichasArticulo";
import type { Familia } from "../lib/familias";
import { sesion } from "../lib/sesion";
import { Confirmacion } from "../components/BajaTercero";
import { CambiarDatosArticulos } from "../components/CambiarDatosArticulos";
import { CambiarPreciosFicha } from "../components/CambiarPreciosFicha";
import { CopiarArticulos } from "../components/CopiarArticulos";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import { ExportarArticulos } from "../components/ExportarArticulos";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { Modal } from "../components/Modal";
import { FichaArticulo } from "./FichaArticulo";

type Uso = "" | "Venta" | "Compra";
type EnBloque = "datos" | "precios" | "copiar" | "etiquetas" | "exportar" | "baja" | "alta" | "eliminar";
interface NoEliminado { id: string; codigo: string | null; nombre: string; motivo: string }
interface Eliminados { eliminados: number; enUso: NoEliminado[] }
const SIN_FAMILIA = "ninguna";

// Las características que se ven como columnas se recuerdan en este navegador.
const VISTAS = "articulos.caracteristicas";
function vistas(): FiltroCaracteristica[] {
  try {
    const ids: unknown = JSON.parse(localStorage.getItem(VISTAS) ?? "[]");
    return Array.isArray(ids) ? ids.map((id) => ({ id: String(id), valor: "" })) : [];
  } catch {
    return [];
  }
}

const usoDe = (a: Articulo) => (a.seVende && a.seCompra ? "Compra y venta" : a.seVende ? "Solo venta" : a.seCompra ? "Solo compra" : "Ninguno");

/**
 * Artículos del grupo: busca en servidor por código, nombre, alias, descripción corta, marca o código de barras, con filtros de
 * familia (con sus subfamilias), clase, marca, fabricante, uso (se vende / se compra), bajas y características, que se ven también como columnas. La ficha se abre a página completa (/productos/{id}, /productos/nuevo).
 */
export function Productos() {
  const toast = useToast();
  const navegar = useIr();
  const gestiona = sesion.tienePermiso("producto.gestionar");
  const exporta = sesion.tienePermiso("datos.exportar");
  const [pagina, setPagina] = useState<PaginaArticulos | null>(null);
  const [familias, setFamilias] = useState<FamiliaArticulo[]>([]);
  const [error, setError] = useState("");
  const [version, setVersion] = useState(0);
  const [texto, setTexto] = useState("");
  const [familia, setFamilia] = useState("");
  const [clase, setClase] = useState<ClaseArticulo | "">("");
  const [uso, setUso] = useState<Uso>("");
  const [marca, setMarca] = useState("");
  const [fabricante, setFabricante] = useState("");
  const marcas = (useMarcas() ?? []).filter((m) => m.articulos > 0);
  const fabricantes = (useFabricantes() ?? []).filter((x) => x.articulos > 0);
  const [verBajas, setVerBajas] = useState(false);
  const [caracteristicas, setCaracteristicas] = useState<Caracteristica[]>([]);
  const [vista, setVista] = useState<FiltroCaracteristica[]>(vistas);
  /** Lo que tiene cada artículo hoy, por característica y artículo. */
  const [valores, setValores] = useState<Record<string, Map<string, ArticuloConCaracteristica>>>({});

  const busqueda = useMemo<SeleccionArticulos>(() => ({
    ...(texto.trim() && { texto: texto.trim() }),
    ...(familia === SIN_FAMILIA ? { sinFamilia: true } : familia ? { familiaId: familia } : {}),
    ...(clase && { clase }),
    ...(uso && { uso }),
    ...(marca && { marcaId: marca }),
    ...(fabricante && { fabricanteId: fabricante }),
    ...(verBajas && { incluirInactivos: true }),
    caracteristicas: vista.filter((f) => f.valor.trim()).map((f) => `${f.id}:${f.valor.trim()}`),
  }), [texto, familia, clase, uso, marca, fabricante, verBajas, vista]);

  const cargar = useCallback(() => {
    const p = new URLSearchParams();
    const { caracteristicas: suyas = [], ...resto } = busqueda;
    for (const [clave, valor] of Object.entries(resto)) p.set(clave, String(valor));
    for (const c of suyas) p.append("caracteristica", c);
    p.set("tamanoPagina", "200");
    api
      .get<PaginaArticulos>(`/productos/buscar?${p.toString()}`)
      .then((r) => {
        setPagina(r);
        setError("");
        setVersion((v) => v + 1);
      })
      .catch((e: Error) => setError(e.message));
  }, [busqueda]);

  // Rebusca al cambiar los filtros, con un pequeño retardo mientras se escribe.
  const primera = useRef(true);
  useEffect(() => {
    const t = setTimeout(cargar, primera.current ? 0 : 250);
    primera.current = false;
    return () => clearTimeout(t);
  }, [cargar]);

  useEffect(() => {
    api.get<FamiliaArticulo[]>("/familias").then((f) => setFamilias(Array.isArray(f) ? f : [])).catch(() => setFamilias([]));
  }, []);

  // Una característica que ya no existe no se queda como columna.
  useEffect(() => {
    api.get<Caracteristica[]>("/caracteristicas").then((l) => {
      if (!Array.isArray(l)) return;
      setCaracteristicas(l);
      setVista((v) => (v.every((f) => l.some((c) => c.id === f.id)) ? v : v.filter((f) => l.some((c) => c.id === f.id))));
    }).catch(() => undefined);
  }, []);
  const idsVista = vista.map((f) => f.id).join(",");
  useEffect(() => {
    try {
      localStorage.setItem(VISTAS, JSON.stringify(idsVista ? idsVista.split(",") : []));
    } catch {
      // Sin almacenamiento, no se recuerdan.
    }
  }, [idsVista]);
  // Se releen con la lista: guardar un artículo puede haber cambiado su valor.
  useEffect(() => {
    for (const id of idsVista ? idsVista.split(",") : []) {
      api.get<ArticuloConCaracteristica[]>(`/caracteristicas/${id}/articulos`)
        .then((l) => setValores((v) => ({ ...v, [id]: new Map((Array.isArray(l) ? l : []).map((a) => [a.productoId, a])) })))
        .catch(() => undefined);
    }
  }, [idsVista, version]);

  // Alta copiada de otro artículo («Duplicar»).
  const [copia, setCopia] = useState<Articulo | null>(null);
  const articulos = pagina?.elementos ?? null;
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(articulos, {
    cargar: (id) => api.get<Articulo>(`/productos/${id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const abrirPorId = (id: string) => {
    api.get<Articulo>(`/productos/${id}`).then((a) => abrir(a)).catch((e: Error) => toast(e.message || "No se pudo abrir el artículo.", "err"));
  };

  // Lo que se hace con muchos a la vez: los marcados, los que se ven o todos los de la búsqueda.
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [enBloque, setEnBloque] = useState<EnBloque | null>(null);
  const [enUso, setEnUso] = useState<NoEliminado[]>([]);
  const conMarcas = marcas.length > 0;
  const columnas: Columna<Articulo>[] = useMemo(
    () => [
      {
        clave: "elegir",
        titulo: "",
        cabecera: (visibles: Articulo[]) => <MarcaFilas claves={visibles.map((a) => a.id)} elegidos={elegidos} onMarcar={(c, m) => setElegidos((antes) => marcarFilas(antes, c, m))} etiqueta="Elegir todos los artículos" />,
        render: (a: Articulo) => (
          <span onClick={(e) => e.stopPropagation()}>
            <MarcaFilas claves={[a.id]} elegidos={elegidos} onMarcar={(c, m) => setElegidos((antes) => marcarFilas(antes, c, m))} etiqueta={`Elegir ${a.nombre}`} />
          </span>
        ),
      },
      { clave: "codigo", titulo: "Código", valor: (a) => a.referencia, render: (a) => <span className="mono">{a.referencia}</span> },
      {
        clave: "nombre",
        titulo: "Artículo",
        valor: (a) => a.nombre,
        render: (a) => (
          <>
            <strong>{a.nombre}</strong>
            {!a.activo && <span className="pill err marca-baja">De baja</span>}
          </>
        ),
      },
      { clave: "clase", titulo: "Clase", filtro: "opciones", valor: (a) => nombreClase(a.clase), render: (a) => nombreClase(a.clase) },
      { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (a) => a.familia ?? "", render: (a) => a.familia ?? "—" },
      ...(conMarcas ? [{ clave: "marca", titulo: "Marca", filtro: "opciones" as const, valor: (a: Articulo) => a.marca ?? "", render: (a: Articulo) => a.marca ?? "—" }] : []),
      { clave: "uso", titulo: "Uso", filtro: "opciones", valor: usoDe, render: usoDe },
      ...vista.flatMap((f): Columna<Articulo>[] => {
        const c = caracteristicas.find((x) => x.id === f.id);
        const de = (a: Articulo) => valores[f.id]?.get(a.id);
        return !c ? [] : [c.tipo === "Numero"
          ? { clave: f.id, titulo: conUnidad(c), numerica: true, valor: (a) => de(a)?.numero ?? null, render: (a) => { const n = de(a)?.numero; return n === null || n === undefined ? "" : cantidad(n); } }
          : { clave: f.id, titulo: c.nombre, filtro: c.tipo === "Lista" || c.tipo === "SiNo" ? "opciones" : undefined, valor: (a) => de(a)?.texto ?? "", render: (a) => de(a)?.texto ?? "" }];
      }),
      { clave: "venta", titulo: "Venta", numerica: true, valor: (a) => a.precioUnitario, render: (a) => eurPrecio(a.precioUnitario) },
      { clave: "iva", titulo: "IVA", numerica: true, valor: (a) => a.porcentajeIva, render: (a) => `${esIgic(a.codigoIva) ? "IGIC " : ""}${cantidad(a.porcentajeIva)} %` },
      {
        clave: "margen",
        titulo: "Margen",
        numerica: true,
        valor: (a) => (a.precioCompra ? margen(a.precioUnitario, a.precioCompra) ?? 0 : 0),
        render: (a) => {
          const m = margen(a.precioUnitario, a.precioCompra);
          return m === null || !a.precioCompra ? "—" : <span className={m < 0 ? "neg" : undefined}>{m.toLocaleString("es-ES")} %</span>;
        },
      },
      { clave: "stock", titulo: "Stock", numerica: true, valor: (a) => (llevaStock(a) ? a.stock : 0), render: (a) => (llevaStock(a) ? cantidad(a.stock) : "—") },
    ],
    [vista, caracteristicas, valores, conMarcas, elegidos],
  );
  const tabla = useTabla(columnas, articulos ?? []);
  // Lo que se ha dejado de ver al cambiar los filtros ya no cuenta.
  const marcados = tabla.visibles.filter((a) => elegidos.has(a.id));
  const alcances: AlcancesArticulos = { elegidos: marcados.map((a) => a.id), visibles: tabla.visibles.map((a) => a.id), total: pagina?.total ?? 0, busqueda };
  const deBaja = marcados.length > 0 && marcados.every((a) => !a.activo);

  function hecho(mensaje: string, tono: "ok" | "err" = "ok") {
    setEnBloque(null);
    setElegidos(new Set());
    toast(mensaje, tono);
    cargar();
  }

  async function ponerActivo(ids: string[], activo: boolean) {
    const r = await api.post<ResultadoFichas>("/productos/modificar", { seleccion: { ids }, valores: { activo: activo ? "Sí" : "No" }, previsualizar: false });
    hecho(r.errores.length > 0 ? resumenFichas(r, activo ? "reactivar" : "dar de baja") : `${cuantosArticulos(r.cambian)} ${activo ? (r.cambian === 1 ? "reactivado" : "reactivados") : "de baja"}.`, r.errores.length > 0 ? "err" : "ok");
  }

  async function eliminar() {
    const r = await api.post<Eliminados>("/productos/eliminar", { seleccion: { ids: alcances.elegidos } });
    setEnUso(r.enUso);
    hecho(r.eliminados === 0 ? "No se ha podido eliminar ninguno." : `${cuantosArticulos(r.eliminados)} ${r.eliminados === 1 ? "eliminado" : "eliminados"}.`, r.eliminados === 0 ? "err" : "ok");
  }

  const hayFiltro = !!(texto || familia || clase || uso || marca || fabricante || vista.some((f) => f.valor.trim()));

  return (
    <>
      <RutaFicha base="/productos" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaArticulo
            key={ficha.apertura}
            articulo={ficha.registro}
            copiaDe={ficha.registro ? null : copia}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onDuplicar={(a) => {
              setCopia(a);
              abrir(null);
            }}
            onAbrirArticulo={abrirPorId}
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
            <h1>Artículos</h1>
            <div className="acciones-lista">
              <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                {verBajas ? "Mostrando bajas" : "Incluir bajas"}
              </button>
              {gestiona && <button type="button" className="btn small secondary" onClick={() => navegar?.("/importar-articulos")}>Importar</button>}
              {exporta && <button type="button" className="btn small secondary" disabled={tabla.visibles.length === 0} onClick={() => setEnBloque("exportar")}>Exportar fichas</button>}
              {gestiona && <button className="btn small" onClick={() => { setCopia(null); abrir(null); }}>+ Nuevo artículo</button>}
            </div>
          </div>

          <div className="acciones-lista filtros-lista">
            <div className="segmentado" role="group" aria-label="Uso del artículo">
              {([["", "Todos"], ["Venta", "Se venden"], ["Compra", "Se compran"]] as [Uso, string][]).map(([valor, nombre]) => (
                <button key={nombre} type="button" className={uso === valor ? "activo" : ""} aria-pressed={uso === valor} onClick={() => setUso(valor)}>
                  {nombre}
                </button>
              ))}
            </div>
            <input className="buscador" type="search" aria-label="Buscar artículos" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
            <select aria-label="Familia" value={familia} onChange={(e) => setFamilia(e.target.value)}>
              <option value="">Todas las familias</option>
              <option value={SIN_FAMILIA}>Sin familia</option>
              {familias.map((f) => (
                <option key={f.id} value={f.id}>{f.rutaCompleta || f.nombre}</option>
              ))}
            </select>
            <select aria-label="Clase" value={clase} onChange={(e) => setClase(e.target.value as ClaseArticulo | "")}>
              <option value="">Todas las clases</option>
              {CLASES_ARTICULO.map((c) => (
                <option key={c.valor} value={c.valor}>{c.nombre}</option>
              ))}
            </select>
            {conMarcas && (
              <select aria-label="Marca" value={marca} onChange={(e) => setMarca(e.target.value)}>
                <option value="">Todas las marcas</option>
                {marcas.map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
              </select>
            )}
            {fabricantes.length > 0 && (
              <select aria-label="Fabricante" value={fabricante} onChange={(e) => setFabricante(e.target.value)}>
                <option value="">Todos los fabricantes</option>
                {fabricantes.map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
              </select>
            )}
            <FiltroCaracteristicas caracteristicas={caracteristicas} filtros={vista} onCambio={setVista} />
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {articulos === null && !error && <p className="muted">Cargando…</p>}

          {marcados.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con los artículos elegidos">
              <strong>{marcados.length === 1 ? "1 elegido" : `${marcados.length} elegidos`}</strong>
              {gestiona && (
                <>
                  <button type="button" className="btn small" onClick={() => setEnBloque("datos")}>Cambiar datos</button>
                  <button type="button" className="btn small secondary" onClick={() => setEnBloque("precios")}>Cambiar precios</button>
                  <button type="button" className="btn small secondary" onClick={() => setEnBloque("copiar")}>Copiar</button>
                  <button type="button" className="btn small secondary" onClick={() => setEnBloque("etiquetas")}>Etiquetas</button>
                  <button type="button" className="btn small secondary" onClick={() => setEnBloque(deBaja ? "alta" : "baja")}>{deBaja ? "Reactivar" : "Dar de baja"}</button>
                  <button type="button" className="btn small secondary" onClick={() => setEnBloque("eliminar")}>Eliminar</button>
                </>
              )}
              {!gestiona && <button type="button" className="btn small" onClick={() => setEnBloque("etiquetas")}>Etiquetas</button>}
              <button type="button" className="btn small terciario" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
            </div>
          )}

          {articulos && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["artículo", "artículos"]}
                totalEnServidor={pagina?.total}
                claveFila={(a) => a.id}
                onFila={(a) => abrir(a)}
                vacio={hayFiltro ? "Ninguno coincide con la búsqueda." : "Aún no hay artículos. Da de alta el primero."}
              />
            </div>
          )}

          {enBloque === "datos" && <CambiarDatosArticulos alcances={alcances} onCerrar={() => setEnBloque(null)} onAplicados={hecho} />}
          {enBloque === "copiar" && <CopiarArticulos alcances={alcances} onCerrar={() => setEnBloque(null)} onAplicados={hecho} />}
          {enBloque === "etiquetas" && <EtiquetasArticulos ids={alcances.elegidos} onCerrar={() => setEnBloque(null)} />}
          {enBloque === "exportar" && <ExportarArticulos alcances={alcances} onCerrar={() => setEnBloque(null)} />}
          {enBloque === "precios" && (
            <CambiarPreciosFicha elegidos={alcances.elegidos} visibles={alcances.visibles} familias={familias as unknown as Familia[]} familiaId={familia === SIN_FAMILIA ? "" : familia} marcaId={marca}
              onCerrar={() => setEnBloque(null)} onAplicados={hecho} />
          )}
          {(enBloque === "baja" || enBloque === "alta") && (
            <Confirmacion titulo={enBloque === "baja" ? `Dar de baja ${cuantosArticulos(marcados.length)}` : `Reactivar ${cuantosArticulos(marcados.length)}`} textoAceptar={enBloque === "baja" ? "Dar de baja" : "Reactivar"}
              onAceptar={() => ponerActivo(alcances.elegidos, enBloque === "alta")} onCancelar={() => setEnBloque(null)}>
              {enBloque === "baja" ? "Dejan de ofrecerse en los documentos nuevos y conservan su histórico. Se pueden reactivar." : "Vuelven a ofrecerse en los documentos."}
            </Confirmacion>
          )}
          {enBloque === "eliminar" && (
            <Confirmacion titulo={`Eliminar ${cuantosArticulos(marcados.length)}`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setEnBloque(null)}>
              Se borran con sus precios, sus proveedores y sus componentes, y no se pueden recuperar. Los que ya se han usado no se eliminan.
            </Confirmacion>
          )}
          {enUso.length > 0 && (
            <Modal titulo="No se han podido eliminar" ancho={760} textoGuardar={`Dar de baja ${enUso.length === 1 ? "el artículo" : `los ${enUso.length}`}`} onCerrar={() => setEnUso([])}
              onGuardar={async () => {
                await ponerActivo(enUso.map((x) => x.id), false);
                setEnUso([]);
              }}>
              <div className="tabla-desplazable previo-precios">
                <table className="tabla-ficha tabla-riesgo" aria-label="Artículos que no se han podido eliminar">
                  <thead><tr><th>Artículo</th><th>Por qué</th></tr></thead>
                  <tbody>{enUso.map((x) => <tr key={x.id}><td className="texto" data-titulo="Artículo"><span>{x.codigo && <span className="mono">{x.codigo} </span>}{x.nombre}</span></td><td className="texto" data-titulo="Por qué"><span>{x.motivo}</span></td></tr>)}</tbody>
                </table>
              </div>
            </Modal>
          )}
        </div>
      )}
    </>
  );
}
