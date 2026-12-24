import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eurPrecio } from "../lib/format";
import { margen, type Articulo, type PaginaArticulos } from "../lib/articulos";
import { conSubfamilias, textoValor, VALORES_DE_FAMILIA, type AplicacionFamilia, type Familia, type ValorDeFamilia } from "../lib/familias";
import type { Opcion } from "../lib/tipos";
import { CambiarPreciosFicha } from "./CambiarPreciosFicha";
import { Modal } from "./Modal";
import { SelectorMaestro } from "./Ficha";

const POR_PAGINA = 200;

interface Props {
  familia: Familia;
  familias: Familia[];
  proveedores: Opcion[];
  puedeEditar: boolean;
  onAbrirArticulo?: (id: string) => void;
  /** Han cambiado artículos: hay que volver a contar. */
  onCambio: () => void;
}

/**
 * Los artículos de una familia (con los de sus subfamilias si se quiere) y su margen frente al objetivo. A los seleccionados, o a
 * todos, se les ponen los valores de la familia o se les pasa a otra.
 */
export function ArticulosFamilia({ familia, familias, proveedores, puedeEditar, onAbrirArticulo, onCambio }: Props) {
  const tieneHijas = familias.some((f) => f.padreId === familia.id);
  const [conHijas, setConHijas] = useState(false);
  const [pagina, setPagina] = useState<PaginaArticulos | null>(null);
  const [error, setError] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [dialogo, setDialogo] = useState<"aplicar" | "pasar" | "precios" | null>(null);
  const [aviso, setAviso] = useState("");

  const leer = useCallback(
    (n: number) => api.get<PaginaArticulos>(
      `/productos/buscar?familiaId=${familia.id}&soloEsaFamilia=${!conHijas}&incluirInactivos=true&pagina=${n}&tamanoPagina=${POR_PAGINA}`),
    [familia.id, conHijas],
  );
  const cargar = useCallback(() => {
    leer(1).then((p) => { setPagina(p); setError(""); }).catch((e: Error) => setError(e.message));
  }, [leer]);
  useEffect(() => {
    setElegidos(new Set());
    cargar();
  }, [cargar]);

  async function verMas() {
    if (!pagina) return;
    const mas = await leer(pagina.pagina + 1).catch((e: Error) => { setError(e.message); return null; });
    if (mas) setPagina({ ...mas, elementos: [...pagina.elementos, ...mas.elementos] });
  }

  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!pagina) return <p className="vacio-ficha">Cargando…</p>;

  const articulos = pagina.elementos;
  const objetivoDe = (a: Articulo) => familias.find((f) => f.id === a.familiaId)?.efectivos?.margenObjetivo ?? familia.efectivos.margenObjetivo;
  const alternar = (id: string) => setElegidos((s) => { const n = new Set(s); if (!n.delete(id)) n.add(id); return n; });
  const todos = articulos.length > 0 && elegidos.size === articulos.length;
  const cuantos = elegidos.size > 0 ? elegidos.size : pagina.total;
  const terminar = (mensaje: string) => {
    setDialogo(null);
    setAviso(mensaje);
    setElegidos(new Set());
    cargar();
    onCambio();
  };

  return (
    <>
      <div className="acciones-lista acciones-pestana">
        {tieneHijas && (
          <label className="casilla">
            <input type="checkbox" checked={conHijas} onChange={(e) => setConHijas(e.target.checked)} />
            También los de sus subfamilias
          </label>
        )}
        {puedeEditar && pagina.total > 0 && (
          <>
            <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setDialogo("aplicar"); }}>Aplicar valores de la familia</button>
            <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setDialogo("pasar"); }}>Cambiar de familia</button>
            <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setDialogo("precios"); }}>Cambiar precios</button>
            <span className="nota-campo" style={{ margin: 0 }}>{elegidos.size > 0 ? `${elegidos.size} seleccionados` : "Todos si no se selecciona ninguno"}</span>
          </>
        )}
      </div>
      {aviso && <p className="aviso" role="status">{aviso}</p>}
      {pagina.total === 0 ? <p className="vacio-ficha">Sin artículos{tieneHijas && !conHijas ? " propios" : ""}.</p> : (
        <table className="tabla-ficha" aria-label="Artículos de la familia">
          <thead>
            <tr>
              {puedeEditar && (
                <th style={{ width: 1 }}>
                  <input type="checkbox" aria-label="Seleccionar todos" checked={todos} style={{ width: "auto", minHeight: 0 }}
                    onChange={() => setElegidos(todos ? new Set() : new Set(articulos.map((a) => a.id)))} />
                </th>
              )}
              <th>Código</th><th>Artículo</th>{conHijas && <th>Familia</th>}<th className="num">Compra</th><th className="num">Venta</th><th className="num">Margen</th><th className="num">Objetivo</th>
            </tr>
          </thead>
          <tbody>
            {articulos.map((a) => {
              const m = a.precioCompra ? margen(a.precioUnitario, a.precioCompra) : null;
              const objetivo = objetivoDe(a);
              const corto = m !== null && objetivo !== null && m < objetivo;
              return (
                <tr key={a.id} className={elegidos.has(a.id) ? "fila-activa" : undefined}>
                  {puedeEditar && (
                    <td data-titulo="Seleccionar"><input type="checkbox" aria-label={`Seleccionar ${a.nombre}`} checked={elegidos.has(a.id)} style={{ width: "auto", minHeight: 0 }} onChange={() => alternar(a.id)} /></td>
                  )}
                  <td className="mono" data-titulo="Código">{a.referencia}</td>
                  <td data-titulo="Artículo">
                    {onAbrirArticulo ? <button type="button" className="enlace" onClick={() => onAbrirArticulo(a.id)}>{a.nombre}</button> : a.nombre}
                    {!a.activo && <span className="pill err">De baja</span>}
                  </td>
                  {conHijas && <td data-titulo="Familia">{a.familia}</td>}
                  <td className="num" data-titulo="Compra">{a.precioCompra ? eurPrecio(a.precioCompra) : "—"}</td>
                  <td className="num" data-titulo="Venta">{eurPrecio(a.precioUnitario)}</td>
                  <td className="num" data-titulo="Margen">{m === null ? "—" : <span className={corto ? "neg" : undefined} title={corto ? "Por debajo del objetivo" : undefined}>{m.toLocaleString("es-ES")} %</span>}</td>
                  <td className="num" data-titulo="Objetivo">{objetivo === null ? "—" : `${objetivo.toLocaleString("es-ES")} %`}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
      {pagina.total > articulos.length && (
        <p className="nota-campo" style={{ marginTop: 10 }}>
          {articulos.length} de {pagina.total}. <button type="button" className="btn small secondary" onClick={() => void verMas()}>Ver más</button>
        </p>
      )}
      {dialogo === "aplicar" && (
        <AplicarFamilia familia={familia} familias={familias} proveedores={proveedores} incluirSubfamilias={conHijas} productoIds={elegidos.size > 0 ? [...elegidos] : null}
          onCerrar={() => setDialogo(null)} onAplicado={terminar} />
      )}
      {dialogo === "precios" && (
        <CambiarPreciosFicha elegidos={[...elegidos]} visibles={articulos.filter((a) => a.activo).map((a) => a.id)} familias={familias} familiaId={familia.id} onCerrar={() => setDialogo(null)} onAplicados={terminar} />
      )}
      {dialogo === "pasar" && (
        <PasarArticulos familia={familia} familias={familias} incluirSubfamilias={conHijas} productoIds={elegidos.size > 0 ? [...elegidos] : null} cuantos={cuantos}
          onCerrar={() => setDialogo(null)} onPasados={terminar} />
      )}
    </>
  );
}

interface PropsProceso {
  familia: Familia;
  familias: Familia[];
  incluirSubfamilias: boolean;
  /** Los seleccionados; null = todos. */
  productoIds: string[] | null;
  onCerrar: () => void;
}

/** Elige qué valores de la familia se ponen en sus artículos y enseña qué cambia antes de hacerlo. */
function AplicarFamilia({ familia, familias, proveedores, incluirSubfamilias, productoIds, onCerrar, onAplicado }: PropsProceso & { proveedores: Opcion[]; onAplicado: (mensaje: string) => void }) {
  // Lo que fija alguna de las familias que entran: con subfamilias, cada artículo recibe lo de la suya.
  const ids = incluirSubfamilias ? conSubfamilias(familia.id, familias) : new Set([familia.id]);
  const queEntran = [familia, ...familias.filter((f) => f.id !== familia.id && ids.has(f.id))];
  const disponibles = VALORES_DE_FAMILIA.filter((v) => queEntran.some((f) => f.efectivos[v.campo] !== null));
  const [valores, setValores] = useState<Set<ValorDeFamilia>>(new Set());
  const [sobrescribir, setSobrescribir] = useState(false);
  const [previa, setPrevia] = useState<AplicacionFamilia | null>(null);
  const [error, setError] = useState("");

  const cuerpo = (previsualizar: boolean) => ({ valores: VALORES_DE_FAMILIA.filter((v) => valores.has(v.valor)).map((v) => v.valor), incluirSubfamilias, sobrescribir, previsualizar, productoIds });
  const clave = JSON.stringify(cuerpo(true));
  useEffect(() => {
    if (valores.size === 0) return setPrevia(null);
    let vigente = true;
    const t = setTimeout(() => {
      api.post<AplicacionFamilia>(`/familias/${familia.id}/aplicar`, JSON.parse(clave))
        .then((r) => { if (vigente) { setPrevia(r); setError(""); } })
        .catch((e: Error) => vigente && setError(e.message));
    }, 200);
    return () => {
      vigente = false;
      clearTimeout(t);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [clave, familia.id]);

  const alternar = (v: ValorDeFamilia) => setValores((s) => { const n = new Set(s); if (!n.delete(v)) n.add(v); return n; });
  async function aplicar() {
    const r = await api.post<AplicacionFamilia>(`/familias/${familia.id}/aplicar`, cuerpo(false));
    onAplicado(r.cambian === 1 ? "1 artículo cambiado." : `${r.cambian} artículos cambiados.`);
  }

  const puedeQuedar = [...valores].some((v) => v === "IvaCompra" || v === "Proveedor" || v === "Intrastat" || v === "PaisOrigen");
  return (
    <Modal titulo={`Aplicar los valores de «${familia.nombre}»`} ancho={820} onCerrar={onCerrar} onGuardar={previa && previa.cambian > 0 ? aplicar : undefined}
      textoGuardar={previa?.cambian === 1 ? "Cambiar 1 artículo" : `Cambiar ${previa?.cambian ?? 0} artículos`}>
      {disponibles.length === 0 ? <p className="vacio-ficha">La familia no define valores. Indícalos en «Artículos nuevos» o «Fiscal» y guarda.</p> : (
        <div className="opciones-aplicar" role="group" aria-label="Valores a aplicar">
          {disponibles.map((v) => (
            <label key={v.valor} className="casilla">
              <input type="checkbox" checked={valores.has(v.valor)} onChange={() => alternar(v.valor)} />
              <span>{v.nombre}: <strong>{familia.efectivos[v.campo] === null ? "el de cada subfamilia" : textoValor(v.valor, familia.efectivos[v.campo] as string | boolean, proveedores)}</strong></span>
            </label>
          ))}
        </div>
      )}
      {puedeQuedar && (
        <label className="casilla">
          <input type="checkbox" checked={sobrescribir} onChange={(e) => setSobrescribir(e.target.checked)} />
          Sustituir también los valores propios de IVA de compra, proveedor, código de mercancía o país
        </label>
      )}
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {previa && (
        <>
          <h3 className="seccion-ficha">{previa.cambian === 0 ? "No cambia ningún artículo" : previa.cambian === 1 ? "1 artículo modificado" : `${previa.cambian} artículos modificados`} de {previa.mirados}</h3>
          {previa.articulos.length > 0 && (
            <table className="tabla-ficha" aria-label="Artículos modificados">
              <thead><tr><th>Código</th><th>Artículo</th><th>Cambia</th></tr></thead>
              <tbody>
                {previa.articulos.map((a) => (
                  <tr key={a.id}>
                    <td className="mono" data-titulo="Código">{a.codigo}</td>
                    <td data-titulo="Artículo">{a.nombre}</td>
                    <td data-titulo="Cambia">
                      {a.cambios.map((c) => (
                        <div key={c.valor}>{VALORES_DE_FAMILIA.find((v) => v.valor === c.valor)?.nombre}: {textoValor(c.valor, c.antes, proveedores)} → {textoValor(c.valor, c.despues, proveedores)}</div>
                      ))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {previa.cambian > previa.articulos.length && <p className="nota-campo">Mostrados los {previa.articulos.length} primeros.</p>}
          {previa.omiten > 0 && (
            <>
              <h3 className="seccion-ficha">{previa.omiten === 1 ? "1 con cambios parciales" : `${previa.omiten} con cambios parciales`}</h3>
              <ul className="lista-omitidos">
                {previa.omitidos.map((o) => <li key={o.id}><span className="mono">{o.codigo}</span> {o.nombre}. {o.motivo}</li>)}
              </ul>
            </>
          )}
        </>
      )}
    </Modal>
  );
}

function PasarArticulos({ familia, familias, incluirSubfamilias, productoIds, cuantos, onCerrar, onPasados }: PropsProceso & { cuantos: number; onPasados: (mensaje: string) => void }) {
  const [destino, setDestino] = useState("");
  const opciones: Opcion[] = familias.filter((f) => f.activo && (incluirSubfamilias || f.id !== familia.id)).map((f) => ({ id: f.id, nombre: f.rutaCompleta }));
  async function pasar() {
    const otra = familias.find((f) => f.id === destino);
    if (!otra) throw new Error("Selecciona la familia de destino.");
    const r = await api.post<{ articulos: number }>(`/familias/${otra.id}/articulos`, productoIds ? { productoIds } : { deFamiliaId: familia.id, incluirSubfamilias });
    onPasados(`${r.articulos === 1 ? "1 artículo pasado" : `${r.articulos} artículos pasados`} a «${otra.nombre}».`);
  }
  return (
    <Modal titulo={cuantos === 1 ? "Cambiar de familia 1 artículo" : `Cambiar de familia ${cuantos} artículos`} textoGuardar="Pasar" onGuardar={pasar} onCerrar={onCerrar}>
      <div className="campo">
        <label htmlFor="fa_destino">Familia de destino</label>
        <SelectorMaestro id="fa_destino" valor={destino} opciones={opciones} onCambio={setDestino} vacioTexto="Selecciona familia" />
      </div>
      <p className="nota-campo" style={{ marginTop: 10 }}>Conservan su IVA, su proveedor y el resto de datos. Las variantes siguen a su artículo.</p>
    </Modal>
  );
}
