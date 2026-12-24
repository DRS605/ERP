import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import {
  copiasDe, copiasPorExistencias, cuantasEtiquetas, filasIniciales, MAXIMO_ETIQUETAS, opcionesRecordadas, peticionEtiquetas, recordarOpciones,
  type ArticuloParaEtiquetar, type EtiquetaPedida, type EtiquetasPrevistas, type FilaEtiqueta, type OpcionesEtiquetasArticulos, type PrecioEnEtiqueta,
} from "../lib/etiquetas";
import { cantidad } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import type { Tarifa } from "../lib/tarifas";
import { cantidadCon } from "../lib/unidades";
import { PosicionYMuestra, SelectorFormatoEtiqueta, useFormatosEtiquetas } from "./HojaEtiquetas";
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
  const formatos = useFormatosEtiquetas();
  const [tarifas, setTarifas] = useState<Tarifa[]>([]);
  const [filas, setFilas] = useState<FilaEtiqueta[] | null>(null);
  const [vista, setVista] = useState<EtiquetasPrevistas | null>(null);
  const [error, setError] = useState("");
  const [falloArticulos, setFalloArticulos] = useState("");

  useEffect(() => {
    let vivo = true;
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
  const hoja = { prefijo: "ea", formatos, formato: o.formato, posicion: o.posicion, onCambio: (c: Partial<Pick<OpcionesEtiquetasArticulos, "formato" | "posicion">>) => setO((x) => ({ ...x, ...c })) };

  async function imprimir() {
    if (total === 0) throw new Error("Indica el número de etiquetas de algún artículo.");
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
          <SelectorFormatoEtiqueta {...hoja} />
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
                <option value="">Tarifa por defecto</option>
                {tarifas.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
              </select>
            </div>
          )}
        </div>
        <div className="opciones-etiquetas" role="group" aria-label="Contenido">
          {casilla("nombre", "Nombre")}
          {casilla("codigo", "Código")}
          {casilla("codigoBarras", "Código de barras")}
          {casilla("codigoSiFalta", "Código del artículo si no tiene código de barras", o.codigoBarras)}
          {casilla("marca", "Marca")}
          {casilla("precioPorKilo", "Precio por kilo", o.precio !== "Ninguno")}
        </div>

        {falloArticulos && <p className="aviso error" role="alert">{falloArticulos}</p>}
        {!filas && !falloArticulos && <p className="vacio-ficha">Cargando…</p>}
        {filas && filas.length === 0 && <p className="vacio-ficha">Sin artículos.</p>}
        {filas && filas.length > 0 && (
          <>
            {(filas.length > 1 || conStock) && (
              <div className="acciones-lista">
                <button type="button" className="btn small secondary" onClick={() => setFilas(filas.map((f) => ({ ...f, copias: "1" })))}>{filas.length > 1 ? "Una de cada" : "Una"}</button>
                {conStock && <button type="button" className="btn small secondary" onClick={() => setFilas(filas.map((f) => ({ ...f, copias: String(copiasPorExistencias(f)) })))}>Según existencias</button>}
              </div>
            )}
            <div className="tabla-desplazable previo-precios">
              <table className="tabla-ficha tabla-lineas tabla-etiquetas" aria-label="Artículos a etiquetar">
                <thead>
                  <tr>
                    <th>Artículo</th>
                    <th>Unidad</th>
                    {conLotes && <th>Lote</th>}
                    {conLotes && <th>Caducidad</th>}
                    <th className="num">Existencias</th>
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
                        <td data-titulo="Unidad">
                          {f.articulo.unidades.length > 1 ? (
                            <select aria-label={`Unidad a etiquetar de ${f.articulo.nombre}`} value={f.unidad} onChange={(e) => poner(f.clave, { unidad: e.target.value })}>
                              {f.articulo.unidades.map((u) => <option key={u.unidad} value={u.unidad}>{u.factor === 1 ? u.unidad : `${u.unidad} de ${cantidad(u.factor)}`}</option>)}
                            </select>
                          ) : f.unidad}
                        </td>
                        {conLotes && <td data-titulo="Lote"><input aria-label={`Lote de ${f.articulo.nombre}`} maxLength={80} value={f.lote} onChange={(e) => poner(f.clave, { lote: e.target.value })} /></td>}
                        {conLotes && <td data-titulo="Caducidad"><input type="date" aria-label={`Caducidad de ${f.articulo.nombre}`} value={f.caducidad} onChange={(e) => poner(f.clave, { caducidad: e.target.value })} /></td>}
                        <td className="num" data-titulo="Existencias">{f.articulo.stock === 0 ? "—" : cantidadCon(f.articulo.stock, f.articulo.unidades[0]?.unidad)}</td>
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

        <PosicionYMuestra {...hoja} muestra={vista?.muestra} vacio={error || total === 0 ? "Sin etiquetas." : "Preparando…"} />

        {error && <p className="aviso error" role="alert">{error}</p>}
        {total > MAXIMO_ETIQUETAS && <p className="aviso error" role="alert">{cuantasEtiquetas(total)} solicitadas: el máximo por impresión es {MAXIMO_ETIQUETAS.toLocaleString("es-ES")}.</p>}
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
