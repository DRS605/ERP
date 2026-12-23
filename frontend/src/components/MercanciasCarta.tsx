import { Fragment, useState } from "react";
import { api } from "../lib/cliente";
import { cantidad as numero, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import {
  adrVacio, filaAdr, filaMercancia, leerNumero, mercanciaSinDatos, mercanciaVacia, numeroTexto, resumenAdr,
  type FilaAdr, type FilaMercancia, type LineaCartaPorte, type ResumenAdr,
} from "../lib/cartasPorte";
import { PUNTOS_MAXIMOS, REGIMENES_ADR, type MedidaAdr, type RegimenAdr } from "../lib/peligrosas";
import type { Articulo } from "../lib/articulos";
import { BuscadorArticulo } from "./BuscadorArticulo";

interface Props {
  lineas: FilaMercancia[];
  /** Cambia las líneas sobre las que haya en ese momento: el cálculo de un artículo llega después. */
  onCambiar: (cambio: (lineas: FilaMercancia[]) => FilaMercancia[]) => void;
  /** Su número, si la carta lleva varios envíos. */
  envio?: number;
  soloLectura: boolean;
}

const esGranel = (embalaje: string) => embalaje.trim().toLowerCase() === "granel";

/** Lo que falta por saber de un artículo para su transporte. */
function faltaDelArticulo(l: FilaMercancia): string {
  if (!l.productoId) return "";
  const falta = [
    !l.embalaje.trim() ? "en qué va (o «Granel») y cuántos bultos son" : "",
    !leerNumero(l.pesoKg) ? "el peso, que no está en la ficha del artículo" : "",
  ].filter(Boolean);
  return falta.length ? `Falta ${falta.join(", y ")}.` : "";
}

/**
 * Mercancías de un envío de la carta de porte. Un artículo trae de su ficha los bultos, el peso, el volumen y, si es mercancía peligrosa, lo que
 * pide el ADR, y se vuelven a calcular al cambiar la cantidad; lo que no es un artículo se escribe.
 */
export function MercanciasCarta({ lineas, onCambiar, envio, soloLectura }: Props) {
  // Con varios envíos en la pantalla, cada campo dice de cuál es.
  const suyo = envio ? ` del envío ${envio}` : "";
  const buscador = `cp_articulo${envio ?? ""}`;
  const [buscando, setBuscando] = useState(false);
  const [error, setError] = useState("");
  const [embalajeAntes, setEmbalajeAntes] = useState("");
  const setLinea = (clave: string, cambio: Partial<FilaMercancia>) => onCambiar((todas) => todas.map((l) => (l.clave === clave ? { ...l, ...cambio } : l)));
  const setAdr = (l: FilaMercancia, cambio: Partial<FilaAdr>) => setLinea(l.clave, { adr: { ...(l.adr ?? adrVacio()), ...cambio } });

  async function calcular(productoId: string, cuanto: number, aGranel: boolean): Promise<LineaCartaPorte | null> {
    setError("");
    try {
      const r = await api.post<LineaCartaPorte[]>("/cartas-porte/calcular", { lineas: [{ productoId, cantidad: cuanto, aGranel }] });
      return r?.[0] ?? null;
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudieron calcular los bultos y el peso.");
      return null;
    }
  }

  async function anadirArticulo(a: Articulo) {
    const linea = await calcular(a.id, 1, false);
    if (!linea) return setError((e) => e || `${a.nombre} es un servicio: no se transporta.`);
    // Ocupa la línea vacía con la que empieza una carta nueva.
    onCambiar((todas) => [...todas.filter((l) => !mercanciaSinDatos(l)), filaMercancia(linea)]);
    setBuscando(false);
  }

  async function cambiaCantidad(l: FilaMercancia) {
    const cuanto = leerNumero(l.cantidad);
    if (!l.productoId || Number.isNaN(cuanto) || cuanto <= 0) return;
    const r = await calcular(l.productoId, cuanto, esGranel(l.embalaje));
    if (!r) return;
    const nueva = filaMercancia(r);
    onCambiar((todas) => todas.map((x) => (x.clave !== l.clave ? x : {
      ...x, bultos: nueva.bultos, pesoKg: nueva.pesoKg, volumenM3: nueva.volumenM3, embalaje: nueva.embalaje || x.embalaje, unidad: nueva.unidad,
      // Lo que se haya corregido en su descripción se queda.
      adr: x.adr && r.adr ? { ...x.adr, cantidad: numeroTexto(r.adr.cantidad) } : x.adr,
    })));
  }

  // A granel no hay bultos, y a la mercancía peligrosa se le antepone el número de peligro.
  async function cambiaEmbalaje(l: FilaMercancia, antes: string) {
    if (!l.productoId || esGranel(l.embalaje) === esGranel(antes)) return;
    const r = await calcular(l.productoId, leerNumero(l.cantidad) || 0, esGranel(l.embalaje));
    if (!r) return;
    setLinea(l.clave, { bultos: r.bultos ? String(r.bultos) : esGranel(l.embalaje) ? "0" : "", ...(l.adr && r.adr ? { adr: { ...filaAdr(r.adr), regimen: l.adr.regimen } } : {}) });
  }

  const suma = (campo: "bultos" | "pesoKg" | "volumenM3") => lineas.reduce((s, l) => s + (leerNumero(l[campo]) || 0), 0);
  const peso = suma("pesoKg");
  const volumen = suma("volumenM3");

  return (
    <fieldset className="ficha-campos" disabled={soloLectura}>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-flota tabla-mercancias" aria-label={`Mercancías${suyo}`}>
          <thead>
            <tr>
              <th>Mercancía</th>
              <th className="num">Cantidad</th>
              <th>Lote</th>
              <th>Embalaje</th>
              <th className="num">Bultos</th>
              <th className="num">Peso (kg)</th>
              <th className="num">Vol. (m³)</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {lineas.map((l, i) => {
              const n = i + 1;
              const falta = faltaDelArticulo(l);
              return (
                <Fragment key={l.clave}>
                  <tr className={l.adr || falta ? "sigue" : undefined}>
                    <td className="col-texto" data-titulo="Mercancía">
                      <textarea aria-label={`Mercancía ${n}${suyo}`} rows={1} maxLength={300} value={l.descripcion} onChange={(e) => setLinea(l.clave, { descripcion: e.target.value.replace(/\s*\n\s*/g, " ") })} />
                    </td>
                    <td className="col-cantidad" data-titulo="Cantidad">
                      <input aria-label={`Cantidad de la mercancía ${n}${suyo}`} inputMode="decimal" className="num" value={l.cantidad}
                        onChange={(e) => setLinea(l.clave, { cantidad: e.target.value })} onBlur={() => void cambiaCantidad(l)} />
                      {l.productoId ? <span className="unidad">{l.unidad}</span> : (
                        <input aria-label={`Unidad de la mercancía ${n}${suyo}`} className="unidad" maxLength={20} value={l.unidad} onChange={(e) => setLinea(l.clave, { unidad: e.target.value })} />
                      )}
                    </td>
                    <td className="col-corto" data-titulo="Lote">
                      <input aria-label={`Lote de la mercancía ${n}${suyo}`} className="mono" maxLength={500} value={l.lote} title={l.lote.length > 12 ? l.lote : undefined} onChange={(e) => setLinea(l.clave, { lote: e.target.value })} />
                    </td>
                    <td className="col-corto" data-titulo="Embalaje">
                      <input aria-label={`Embalaje de la mercancía ${n}${suyo}`} maxLength={40} value={l.embalaje} onFocus={() => setEmbalajeAntes(l.embalaje)}
                        onChange={(e) => setLinea(l.clave, { embalaje: e.target.value })} onBlur={() => void cambiaEmbalaje(l, embalajeAntes)} />
                    </td>
                    <td data-titulo="Bultos">
                      <input aria-label={`Bultos de la mercancía ${n}${suyo}`} inputMode="numeric" className="num" value={l.bultos} onChange={(e) => setLinea(l.clave, { bultos: e.target.value })} />
                    </td>
                    <td data-titulo="Peso (kg)">
                      <input aria-label={`Peso de la mercancía ${n}${suyo}`} inputMode="decimal" className="num" value={l.pesoKg} onChange={(e) => setLinea(l.clave, { pesoKg: e.target.value })} />
                    </td>
                    <td data-titulo="Vol. (m³)">
                      <input aria-label={`Volumen de la mercancía ${n}${suyo}`} inputMode="decimal" className="num" value={l.volumenM3} onChange={(e) => setLinea(l.clave, { volumenM3: e.target.value })} />
                    </td>
                    <td className="acciones-fila">
                      {!l.adr && (
                        <button type="button" className="btn small ghost" aria-label={`La mercancía ${n}${suyo} es peligrosa`} onClick={() => setAdr(l, {})}>ADR</button>
                      )}
                      <button type="button" className="btn small ghost" aria-label={`Quitar la mercancía ${n}${suyo}`} disabled={lineas.length === 1}
                        onClick={() => onCambiar((todas) => todas.filter((x) => x.clave !== l.clave))}>Quitar</button>
                    </td>
                  </tr>
                  {(l.adr || falta) && (
                    <tr className="fila-adr">
                      <td colSpan={8}>
                        {falta && <p className="nota-campo">{falta}</p>}
                        {l.adr && <LineaAdr n={`${n}${suyo}`} adr={l.adr} onCambiar={(cambio) => setAdr(l, cambio)} onQuitar={() => setLinea(l.clave, { adr: null })} />}
                      </td>
                    </tr>
                  )}
                </Fragment>
              );
            })}
          </tbody>
          <tfoot>
            <tr>
              <td colSpan={4}><strong>Total</strong></td>
              <td className="num" data-titulo="Bultos"><strong>{numero(suma("bultos"))}</strong></td>
              <td className="num" data-titulo="Peso (kg)"><strong>{peso.toLocaleString("es-ES", { maximumFractionDigits: 3 })}</strong></td>
              <td className="num" data-titulo="Vol. (m³)"><strong>{volumen ? volumen.toLocaleString("es-ES", { maximumFractionDigits: 3 }) : ""}</strong></td>
              <td />
            </tr>
          </tfoot>
        </table>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!soloLectura && (
        <div className="pie-lista pie-mercancias">
          {buscando ? (
            <div className="buscador-en-linea">
              <label htmlFor={buscador}>Artículo</label>
              <BuscadorArticulo id={buscador} onElegir={(a) => void anadirArticulo(a)} autoFocus />
              <button type="button" className="btn small ghost" onClick={() => setBuscando(false)}>Cancelar</button>
            </div>
          ) : (
            <>
              <button type="button" className="btn small secondary" onClick={() => setBuscando(true)}>+ Añadir artículo</button>
              <button type="button" className="btn small ghost" onClick={() => onCambiar((todas) => [...todas, mercanciaVacia()])}>+ Escribir otra mercancía</button>
            </>
          )}
        </div>
      )}
    </fieldset>
  );
}

/** De todo lo que lleva el vehículo: si se pasa de lo que puede cargar y lo que suma de mercancías peligrosas. */
export function ResumenCarga({ lineas, cargaUtil, avisosAdr }: {
  lineas: FilaMercancia[];
  /** Lo que puede llevar el vehículo elegido, con su nombre. */
  cargaUtil: { kilos: number; de: string } | null;
  /** Para mercancías peligrosas: los avisos del transporte (certificado del conductor, equipo del vehículo). */
  avisosAdr: (resumen: ResumenAdr) => string[];
}) {
  const peso = lineas.reduce((s, l) => s + (leerNumero(l.pesoKg) || 0), 0);
  const resumen = resumenAdr(lineas);
  return (
    <>
      {cargaUtil && peso > cargaUtil.kilos && (
        <div className="aviso" role="status">La mercancía pesa {numero(peso)} kg y {cargaUtil.de} puede llevar {numero(cargaUtil.kilos)} kg.</div>
      )}
      {resumen && <CuadroAdr resumen={resumen} avisos={avisosAdr(resumen)} />}
    </>
  );
}

function LineaAdr({ n, adr, onCambiar, onQuitar }: { n: string; adr: FilaAdr; onCambiar: (cambio: Partial<FilaAdr>) => void; onQuitar: () => void }) {
  return (
    <div className="linea-adr" role="group" aria-label={`Mercancía peligrosa de la línea ${n}`}>
      <label className="adr-texto">
        <span>Mercancía peligrosa (ADR)</span>
        <input aria-label={`Descripción ADR de la mercancía ${n}`} maxLength={800} value={adr.texto} onChange={(e) => onCambiar({ texto: e.target.value })} />
      </label>
      <label>
        <span>Categoría</span>
        <select aria-label={`Categoría de transporte de la mercancía ${n}`} value={adr.categoria} onChange={(e) => onCambiar({ categoria: e.target.value })}>
          <option value="">Sin indicar</option>
          {["0", "1", "2", "3", "4"].map((c) => <option key={c} value={c}>{c}</option>)}
        </select>
      </label>
      <label>
        <span>Total</span>
        <span className="adr-cantidad">
          <input aria-label={`Cantidad ADR de la mercancía ${n}`} inputMode="decimal" className="num" value={adr.cantidad} onChange={(e) => onCambiar({ cantidad: e.target.value })} />
          <select aria-label={`Medida ADR de la mercancía ${n}`} value={adr.medida} onChange={(e) => onCambiar({ medida: e.target.value as MedidaAdr })}>
            <option value="Litros">litros</option>
            <option value="Kilos">kilos</option>
          </select>
        </span>
      </label>
      <label className="adr-regimen">
        <span>Cómo va</span>
        <select aria-label={`Régimen ADR de la mercancía ${n}`} value={adr.regimen} onChange={(e) => onCambiar({ regimen: e.target.value as RegimenAdr })}>
          {REGIMENES_ADR.map((r) => <option key={r.valor} value={r.valor}>{r.nombre}</option>)}
        </select>
      </label>
      <button type="button" className="btn small ghost" aria-label={`La mercancía ${n} no es peligrosa`} onClick={onQuitar}>No es peligrosa</button>
    </div>
  );
}

/** Lo que suma el vehículo y si hay que cumplir todo el ADR. */
function CuadroAdr({ resumen, avisos }: { resumen: ResumenAdr; avisos: string[] }) {
  const lleva = (c: ResumenAdr["categorias"][number]) => [c.litros ? `${numero(c.litros)} litros` : "", c.kilos ? `${numero(c.kilos)} kilos` : ""].filter(Boolean).join(" y ") || "sin cantidad";
  return (
    <section className="cuadro-adr" aria-label="Mercancías peligrosas del vehículo">
      <h3 className="seccion-ficha">Mercancías peligrosas</h3>
      {resumen.categorias.map((c) => (
        <p key={c.categoria}>Categoría de transporte {c.categoria}: <strong>{lleva(c)}</strong>{c.puntos === null ? "" : ` · ${numero(c.puntos)} puntos`}</p>
      ))}
      {resumen.kilosLimitada > 0 && <p>En cantidades limitadas: <strong>{numero(resumen.kilosLimitada)} kg</strong> brutos.</p>}
      {resumen.categorias.length > 0 && (
        <p>
          {resumen.pideAdr
            ? `Suma ${numero(resumen.puntos)} puntos${resumen.puntos > PUNTOS_MAXIMOS ? ` y pasa de ${numero(PUNTOS_MAXIMOS)}` : " y lleva mercancía de categoría 0"}: hacen falta el certificado ADR del conductor y los paneles naranja.`
            : `Suma ${numero(resumen.puntos)} de ${numero(PUNTOS_MAXIMOS)} puntos: no hacen falta el certificado ADR del conductor ni los paneles naranja.`}
        </p>
      )}
      {avisos.map((a) => <div key={a} className="aviso" role="status">{a}</div>)}
    </section>
  );
}

/** Los avisos del conductor y del vehículo con una carga que pide todo el ADR. */
export function avisosTransporteAdr(d: { conductor: string; adrHasta: string; fechaCarga: string; vehiculoSinEquipo: string | null }): string[] {
  const dia = d.fechaCarga || hoyIso();
  return [
    !d.conductor ? "Falta indicar el conductor, que ha de tener certificado ADR."
      : !d.adrHasta ? `${d.conductor} no tiene puesto el certificado ADR.`
        : d.adrHasta < dia ? `El certificado ADR de ${d.conductor} caducó el ${fecha(d.adrHasta)}.` : "",
    d.vehiculoSinEquipo ? `${d.vehiculoSinEquipo} no tiene marcado el equipo ADR en la ficha del transportista.` : "",
  ].filter(Boolean);
}
