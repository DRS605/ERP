import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import {
  copiasDe, copiasPorExistencias, cuantasEtiquetas, filasIniciales, MAXIMO_ETIQUETAS, medidaDeRollo, opcionesRecordadas, peticionEtiquetas, recordarOpciones, rolloDe,
  type ArticuloParaEtiquetar, type EtiquetaPedida, type EtiquetasPrevistas, type FilaEtiqueta, type FormatoEtiqueta, type OpcionesEtiquetasArticulos, type PrecioEnEtiqueta,
} from "../lib/etiquetas";
import { cantidad } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import type { Tarifa } from "../lib/tarifas";
import { cantidadCon } from "../lib/unidades";
import { Modal } from "./Modal";

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => [] as T[]);

interface Props {
  /** Los artículos que se etiquetan; de uno con variantes, sus variantes. */
  ids: string[];
  /** Lo que ya se sabe de lo que se quiere: qué unidad, cuántas, de qué lote. */
  pedidas?: EtiquetaPedida[];
  onCerrar: () => void;
}

/**
 * Etiquetas de artículos con su código de barras, su precio y su lote: cuántas de cada uno, de la unidad o de la caja, en qué hoja o
 * rollo y qué llevan. Enseña la primera tal como saldrá y lo que no va a salir como se espera.
 */
export function EtiquetasArticulos({ ids, pedidas, onCerrar }: Props) {
  const [o, setO] = useState<OpcionesEtiquetasArticulos>(opcionesRecordadas);
  const [formatos, setFormatos] = useState<FormatoEtiqueta[]>([]);
  const [tarifas, setTarifas] = useState<Tarifa[]>([]);
  const [filas, setFilas] = useState<FilaEtiqueta[] | null>(null);
  const [vista, setVista] = useState<EtiquetasPrevistas | null>(null);
  const [error, setError] = useState("");
  const [falloArticulos, setFalloArticulos] = useState("");

  useEffect(() => {
    let vivo = true;
    void lista<FormatoEtiqueta>("/productos/etiquetas/formatos").then((l) => vivo && setFormatos(l));
    void lista<Tarifa>("/tarifas?soloActivas=true").then((l) => vivo && setTarifas(l));
    api.post<ArticuloParaEtiquetar[]>("/productos/etiquetas/articulos", { seleccion: { ids } })
      .then((l) => vivo && setFilas(filasIniciales(Array.isArray(l) ? l : [], pedidas)))
      .catch((e: Error) => vivo && setFalloArticulos(e.message || "No se pudieron leer los artículos."));
    return () => {
      vivo = false;
    };
    // Los artículos son los de cuando se abre.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const total = (filas ?? []).reduce((n, f) => n + copiasDe(f), 0);
  const cuerpo = useMemo(() => JSON.stringify(peticionEtiquetas(filas ?? [], o)), [filas, o]);
  useEffect(() => {
    if (total === 0 || total > MAXIMO_ETIQUETAS) {
      setVista(null);
      setError("");
      return;
    }
    let vivo = true;
    const espera = setTimeout(() => {
      api.post<EtiquetasPrevistas>("/productos/etiquetas/muestra", JSON.parse(cuerpo))
        .then((v) => {
          if (!vivo) return;
          setVista(v ?? null);
          setError("");
        })
        .catch((e: Error) => {
          if (!vivo) return;
          setVista(null);
          setError(e.message || "No se pudieron preparar las etiquetas.");
        });
    }, 300);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [cuerpo, total]);

  const cambiar = <K extends keyof OpcionesEtiquetasArticulos>(clave: K, valor: OpcionesEtiquetasArticulos[K]) => setO((x) => ({ ...x, [clave]: valor }));
  const poner = (clave: number, cambio: Partial<FilaEtiqueta>) => setFilas((fs) => (fs ?? []).map((f) => (f.clave === clave ? { ...f, ...cambio } : f)));
  const formato = formatos.find((f) => f.codigo === o.formato) ?? null;
  const aMedida = formatos.length > 0 && !formato ? medidaDeRollo(o.formato) : null;
  const hojas = formatos.filter((f) => !f.esRollo);
  const rollos = formatos.filter((f) => f.esRollo);

  function elegirFormato(codigo: string) {
    // La posición de partida tiene que caber en la hoja nueva.
    const nuevo = formatos.find((f) => f.codigo === codigo);
    setO((x) => ({ ...x, formato: codigo, posicion: nuevo && x.posicion > nuevo.porHoja ? 1 : x.posicion }));
  }

  async function imprimir() {
    if (total === 0) throw new Error("Pon cuántas etiquetas quieres de algún artículo.");
    await descargarListado("/productos/etiquetas/pdf", `etiquetas-articulos-${hoyIso().replace(/-/g, "")}.pdf`, JSON.parse(cuerpo));
    recordarOpciones(o);
    onCerrar();
  }

  const conLotes = (filas ?? []).some((f) => f.articulo.seguimiento !== "Ninguno" || f.lote);
  const conStock = (filas ?? []).some((f) => f.articulo.stock > 0);
  const casilla = (clave: "nombre" | "codigo" | "codigoBarras" | "codigoSiFalta" | "marca" | "precioPorKilo", texto: string, puede = true) => (
    <label className="casilla"><input type="checkbox" checked={puede && o[clave]} disabled={!puede} onChange={(e) => cambiar(clave, e.target.checked)} /> {texto}</label>
  );

  return (
    <Modal titulo="Etiquetas de artículos" ancho={940} onGuardar={imprimir} onCerrar={onCerrar} textoGuardar="Imprimir etiquetas">
      <div className="dialogo-etiquetas">
        <div className="cabecera-pedido">
          <div className="ancha">
            <label htmlFor="ea_formato">Hoja o rollo</label>
            <select id="ea_formato" value={aMedida ? "medida" : o.formato} onChange={(e) => elegirFormato(e.target.value === "medida" ? "rollo-60x40" : e.target.value)}>
              {formatos.length === 0 && <option value={o.formato}>Cargando…</option>}
              {hojas.length > 0 && <optgroup label="Hojas A4">{hojas.map((f) => <option key={f.codigo} value={f.codigo}>{f.nombre}</option>)}</optgroup>}
              {rollos.length > 0 && (
                <optgroup label="Rollos">
                  {rollos.map((f) => <option key={f.codigo} value={f.codigo}>{f.nombre}</option>)}
                  <option value="medida">Rollo de otra medida</option>
                </optgroup>
              )}
            </select>
          </div>
          {aMedida && (
            <>
              <div>
                <label htmlFor="ea_ancho">Ancho en mm</label>
                <input id="ea_ancho" inputMode="decimal" autoComplete="off" value={aMedida.ancho} onChange={(e) => cambiar("formato", rolloDe(e.target.value.replace(/[^\d.,]/g, ""), aMedida.alto))} />
              </div>
              <div>
                <label htmlFor="ea_alto">Alto en mm</label>
                <input id="ea_alto" inputMode="decimal" autoComplete="off" value={aMedida.alto} onChange={(e) => cambiar("formato", rolloDe(aMedida.ancho, e.target.value.replace(/[^\d.,]/g, "")))} />
              </div>
            </>
          )}
          <div>
            <label htmlFor="ea_precio">Precio</label>
            <select id="ea_precio" value={o.precio} onChange={(e) => cambiar("precio", e.target.value as PrecioEnEtiqueta)}>
              <option value="ConIva">Con IVA</option>
              <option value="SinIva">Sin IVA</option>
              <option value="Ninguno">Sin precio</option>
            </select>
          </div>
          {o.precio !== "Ninguno" && tarifas.length > 0 && (
            <div>
              <label htmlFor="ea_tarifa">Tarifa</label>
              <select id="ea_tarifa" value={o.tarifaId} onChange={(e) => cambiar("tarifaId", e.target.value)}>
                <option value="">La de por defecto</option>
                {tarifas.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
              </select>
            </div>
          )}
        </div>
        <div className="opciones-etiquetas" role="group" aria-label="Qué llevan">
          {casilla("nombre", "Nombre")}
          {casilla("codigo", "Código")}
          {casilla("codigoBarras", "Código de barras")}
          {casilla("codigoSiFalta", "Si no tiene, su código en barras", o.codigoBarras)}
          {casilla("marca", "Marca")}
          {casilla("precioPorKilo", "Precio por kilo", o.precio !== "Ninguno")}
        </div>

        {falloArticulos && <p className="aviso error" role="alert">{falloArticulos}</p>}
        {!filas && !falloArticulos && <p className="vacio-ficha">Cargando…</p>}
        {filas && filas.length === 0 && <p className="vacio-ficha">No queda ningún artículo.</p>}
        {filas && filas.length > 0 && (
          <>
            {(filas.length > 1 || conStock) && (
              <div className="acciones-lista">
                <button type="button" className="btn small secondary" onClick={() => setFilas(filas.map((f) => ({ ...f, copias: "1" })))}>{filas.length > 1 ? "Una de cada" : "Una"}</button>
                {conStock && <button type="button" className="btn small secondary" onClick={() => setFilas(filas.map((f) => ({ ...f, copias: String(copiasPorExistencias(f)) })))}>Tantas como existencias</button>}
              </div>
            )}
            <div className="tabla-desplazable previo-precios">
              <table className="tabla-ficha tabla-lineas tabla-etiquetas" aria-label="Artículos que se etiquetan">
                <thead>
                  <tr>
                    <th>Artículo</th>
                    <th>Se etiqueta</th>
                    {conLotes && <th>Lote</th>}
                    {conLotes && <th>Caducidad</th>}
                    <th className="num">Hay</th>
                    <th className="num">Etiquetas</th>
                    <th aria-label="Quitar" />
                  </tr>
                </thead>
                <tbody>
                  {filas.map((f) => {
                    const suya = f.articulo.unidades.find((u) => u.unidad === f.unidad);
                    return (
                      <tr key={f.clave}>
                        <td className="texto" data-titulo="Artículo">
                          <span>{f.articulo.nombre}<span className="dato-menor mono">{suya?.codigoBarras ?? f.articulo.codigo}</span></span>
                        </td>
                        <td data-titulo="Se etiqueta">
                          {f.articulo.unidades.length > 1 ? (
                            <select aria-label={`Qué se etiqueta de ${f.articulo.nombre}`} value={f.unidad} onChange={(e) => poner(f.clave, { unidad: e.target.value })}>
                              {f.articulo.unidades.map((u) => <option key={u.unidad} value={u.unidad}>{u.factor === 1 ? u.unidad : `${u.unidad} de ${cantidad(u.factor)}`}</option>)}
                            </select>
                          ) : f.unidad}
                        </td>
                        {conLotes && <td data-titulo="Lote"><input aria-label={`Lote de ${f.articulo.nombre}`} maxLength={80} value={f.lote} onChange={(e) => poner(f.clave, { lote: e.target.value })} /></td>}
                        {conLotes && <td data-titulo="Caducidad"><input type="date" aria-label={`Caducidad de ${f.articulo.nombre}`} value={f.caducidad} onChange={(e) => poner(f.clave, { caducidad: e.target.value })} /></td>}
                        <td className="num" data-titulo="Hay">{f.articulo.stock === 0 ? "—" : cantidadCon(f.articulo.stock, f.articulo.unidades[0]?.unidad)}</td>
                        <td className="num" data-titulo="Etiquetas">
                          <input className="num" type="number" min={0} max={MAXIMO_ETIQUETAS} step={1} aria-label={`Etiquetas de ${f.articulo.nombre}`} value={f.copias} onChange={(e) => poner(f.clave, { copias: e.target.value })} />
                        </td>
                        <td>{filas.length > 1 && <button type="button" className="boton-icono" aria-label={`Quitar ${f.articulo.nombre}`} onClick={() => setFilas(filas.filter((x) => x.clave !== f.clave))}>✕</button>}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </>
        )}

        <div className={formato && !formato.esRollo ? "hoja-y-muestra" : undefined}>
          {formato && !formato.esRollo && (
            <div className="campo">
              <label id="ea_posicion">Empezar en la etiqueta {o.posicion}</label>
              <div className="hoja-etiquetas" role="group" aria-labelledby="ea_posicion"
                style={{ gridTemplateColumns: `repeat(${formato.columnas}, 1fr)`, aspectRatio: `${formato.columnas * formato.ancho} / ${formato.filas * formato.alto}` }}>
                {Array.from({ length: formato.porHoja }, (_, i) => i + 1).map((n) => (
                  <button key={n} type="button" aria-label={`Empezar en la posición ${n}`} aria-pressed={o.posicion === n}
                    className={n < o.posicion ? "usada" : n === o.posicion ? "primera" : ""} onClick={() => cambiar("posicion", n)} />
                ))}
              </div>
            </div>
          )}
          <div className="campo">
            <label>Primera etiqueta</label>
            {vista?.muestra
              ? <img className="muestra-articulo" src={`data:image/png;base64,${vista.muestra}`} alt="Así sale la primera etiqueta" />
              : <p className="vacio-ficha">{error || total === 0 ? "Sin etiquetas." : "Preparando…"}</p>}
          </div>
        </div>

        {error && <p className="aviso error" role="alert">{error}</p>}
        {total > MAXIMO_ETIQUETAS && <p className="aviso error" role="alert">Son {cuantasEtiquetas(total)}: como mucho {MAXIMO_ETIQUETAS.toLocaleString("es-ES")} de una vez.</p>}
        {vista && (
          <p className="resumen-etiquetas" aria-live="polite">
            <strong>{cuantasEtiquetas(vista.etiquetas)}</strong>{formato && !formato.esRollo && ` en ${vista.hojas === 1 ? "1 hoja" : `${vista.hojas} hojas`}`}
          </p>
        )}
        {(vista?.avisos ?? []).map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      </div>
    </Modal>
  );
}
