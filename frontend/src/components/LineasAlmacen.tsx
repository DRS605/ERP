import { useEffect, useMemo, useState } from "react";
import type { Articulo } from "../lib/articulos";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { api } from "../lib/cliente";
import {
  conLeidoAlmacen, datosTipo, DE_DONDE_TOQUE, huecoDe, lineaEscrita, loteDelOrigen, numero, origenDeLote, OTRO_SITIO,
  type LineaEscrita, type TipoDocumento,
} from "../lib/documentosAlmacen";
import { eur } from "../lib/format";
import { redondear } from "../lib/redondeo";
import {
  claveHueco, describirHueco, nombreUbicacion, ubicacionesDeEntrada, type CosteSalida, type DisponibilidadArticulo, type Hueco, type Ubicacion,
} from "../lib/movimientosStock";
import { cantidadCon, unidadPara } from "../lib/unidades";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { Campo } from "./Ficha";
import { LectorCodigos } from "./LectorCodigos";

interface Props {
  tipo: TipoDocumento;
  almacenId: string;
  /** En un traspaso, a qué almacén va; vacío si no se sabe. */
  destinoId?: string;
  lineas: LineaEscrita[];
  onCambio: (lineas: (antes: LineaEscrita[]) => LineaEscrita[]) => void;
}

/** Lo que hay de cada artículo de las líneas, por almacén y sitio. Null mientras llega. */
function useDisponibles(ids: string[], activo: boolean) {
  const [hay, setHay] = useState<Map<string, DisponibilidadArticulo>>(new Map());
  const faltan = activo ? [...new Set(ids)].filter((id) => !hay.has(id)).join(",") : "";
  useEffect(() => {
    if (!faltan) return;
    let vigente = true;
    void Promise.all(faltan.split(",").map((id) => api.get<DisponibilidadArticulo>(`/inventario/disponibilidad/${id}`).then((d) => [id, d] as const).catch(() => [id, null] as const)))
      .then((todas) => {
        if (vigente) setHay((antes) => new Map([...antes, ...todas.map(([id, d]) => [id, d ?? { fisicoTotal: 0, reservadoTotal: 0, disponibleTotal: 0, porAlmacen: [] }] as const)]));
      });
    return () => {
      vigente = false;
    };
  }, [faltan]);
  return hay;
}

/** Las ubicaciones de un almacén; ninguna mientras llegan. */
function useUbicaciones(almacenId: string) {
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);
  useEffect(() => {
    setUbicaciones([]);
    if (!almacenId) return;
    let vigente = true;
    api.get<Ubicacion[]>(`/inventario/ubicaciones?almacenId=${almacenId}`).then((l) => vigente && setUbicaciones(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [almacenId]);
  return ubicaciones;
}

/** Lo que vale sacar cada cantidad, con el método de valoración de la empresa. */
function useValores(lineas: LineaEscrita[], almacenId: string, activo: boolean) {
  const [valores, setValores] = useState<Map<string, number>>(new Map());
  const clave = (l: LineaEscrita) => (l.articulo && (numero(l.cantidad) ?? 0) > 0 ? `${l.articulo.id}?cantidad=${numero(l.cantidad)}&almacenId=${almacenId}` : "");
  const faltan = activo ? [...new Set(lineas.map(clave))].filter((c) => c && !valores.has(c)).join(" ") : "";
  useEffect(() => {
    if (!faltan) return;
    let vigente = true;
    const espera = setTimeout(() => {
      void Promise.all(faltan.split(" ").map((c) => api.get<CosteSalida>(`/inventario/coste/${c}`).then((x) => [c, x?.importe ?? 0] as const).catch(() => [c, 0] as const)))
        .then((todos) => vigente && setValores((antes) => new Map([...antes, ...todos])));
    }, 300);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [faltan]);
  return (l: LineaEscrita) => valores.get(clave(l)) ?? null;
}

/** Los artículos de un documento de almacén: cuánto y, según lo que se haga, a dónde va, de dónde sale o qué se ha contado. */
export function LineasAlmacen({ tipo, almacenId, destinoId = "", lineas, onCambio }: Props) {
  const entrada = tipo === "Entrada";
  const contado = tipo === "Regularizacion";
  const datos = datosTipo(tipo);
  const traspaso = tipo === "Traspaso";
  const ubicaciones = useUbicaciones(almacenId);
  const enDestino = ubicacionesDeEntrada(useUbicaciones(destinoId));
  const [busquedas, setBusquedas] = useState(0);
  const [ultima, setUltima] = useState("");
  const hay = useDisponibles(lineas.flatMap((l) => (l.articulo ? [l.articulo.id] : [])), !entrada);
  const valor = useValores(lineas, almacenId, tipo === "Salida" || tipo === "Consumo");

  const cambiar = (clave: string) => (cambio: Partial<LineaEscrita>) => onCambio((antes) => antes.map((l) => (l.clave === clave ? { ...l, ...cambio } : l)));
  function anadir(articulo: Articulo) {
    const nueva = lineaEscrita({ articulo });
    onCambio((antes) => [...antes, nueva]);
    // La cantidad es lo siguiente que se escribe, y con Intro se vuelve a buscar.
    setUltima(nueva.clave);
    setBusquedas((n) => n + 1);
  }
  const importe = (l: LineaEscrita) => (entrada ? (l.coste.trim() ? redondear((numero(l.cantidad) ?? 0) * (numero(l.coste) ?? 0)) : null) : valor(l));
  const total = useMemo(() => lineas.reduce((t, l) => t + (importe(l) ?? 0), 0), [lineas, valor]); // eslint-disable-line react-hooks/exhaustive-deps
  const enAlmacen = (l: LineaEscrita): Hueco[] | null => {
    const d = l.articulo && hay.get(l.articulo.id);
    return d ? (Array.isArray(d.porAlmacen) ? d.porAlmacen : []).find((a) => a.almacenId === almacenId)?.huecos ?? [] : null;
  };

  return (
    <>
      <div className="rejilla anadir-lineas">
        <Campo etiqueta="Añadir un artículo" id="la_articulo" ancho={3}><BuscadorArticulo key={busquedas} id="la_articulo" onElegir={anadir} /></Campo>
        <div className="campo ancho-3"><LectorCodigos onLeido={(l: ArticuloLeido) => onCambio((antes) => conLeidoAlmacen(antes, l, tipo))} /></div>
      </div>
      {lineas.length === 0 ? <p className="vacio-ficha">Todavía no hay ningún artículo.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas lineas-almacen" aria-label="Artículos del documento">
            <thead>
              <tr>
                <th>Artículo</th>
                {entrada ? <><th className="num">{datos.cantidad}</th><th>Lote</th><th>Caducidad</th><th>Ubicación</th><th className="num">Coste</th></>
                  : <><th>{contado ? "Qué se ha contado" : "De dónde"}</th>{contado && <th className="num">Había</th>}<th className="num">{datos.cantidad}</th></>}
                {traspaso ? enDestino.length > 0 && <th>Dónde se deja</th> : <th className="num">{contado ? "Diferencia" : "Valor"}</th>}
                <th aria-label="Acciones" />
              </tr>
            </thead>
            {lineas.map((l, i) => (
              <Linea key={l.clave} linea={l} n={i + 1} tipo={tipo} huecos={enAlmacen(l)} ubicaciones={ubicaciones} destinos={enDestino} mismoAlmacen={traspaso && destinoId === almacenId} importe={importe(l)} enfocar={l.clave === ultima}
                onCambio={cambiar(l.clave)} onQuitar={() => onCambio((antes) => antes.filter((x) => x.clave !== l.clave))}
                onSeguir={() => document.getElementById("la_articulo")?.focus()} />
            ))}
            {!contado && total > 0 && (
              <tfoot>
                <tr><td colSpan={entrada ? 6 : 3}>{entrada ? "Valor de lo que lleva coste" : "Valor aproximado de lo que sale"}</td><td className="num"><strong>{eur(total)}</strong></td><td /></tr>
              </tfoot>
            )}
          </table>
        </div>
      )}
    </>
  );
}

function Linea({ linea: l, n, tipo, huecos, ubicaciones, destinos, mismoAlmacen, importe, enfocar, onCambio, onQuitar, onSeguir }: {
  linea: LineaEscrita; n: number; tipo: TipoDocumento; huecos: Hueco[] | null; ubicaciones: Ubicacion[]; destinos: Ubicacion[]; mismoAlmacen: boolean; importe: number | null; enfocar: boolean;
  onCambio: (cambio: Partial<LineaEscrita>) => void; onQuitar: () => void; onSeguir: () => void;
}) {
  const [mas, setMas] = useState(!!(l.observaciones || l.fabricado || l.loteProveedor));
  const entrada = tipo === "Entrada";
  const contado = tipo === "Regularizacion";
  const traspaso = tipo === "Traspaso";
  const unidad = l.articulo?.unidad;
  const deSerie = l.articulo?.seguimiento === "Serie";
  const conLotes = l.articulo?.seguimiento !== "Ninguno";
  const lote = loteDelOrigen(l.origen);
  // Solo se saca de donde hay; se cuenta también lo que el programa cree que está a cero o en negativo.
  const elegibles = (huecos ?? []).filter((h) => contado || h.cantidad > 0);
  // Al contar hay que decir qué: si solo hay un sitio, es ese.
  const origen = contado && !l.origen && huecos ? (elegibles.length === 0 ? OTRO_SITIO : elegibles.length === 1 ? claveHueco(elegibles[0]) : "") : l.origen;
  useEffect(() => {
    if (origen !== l.origen) onCambio({ origen });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [origen, l.origen]);
  const otroSitio = origen === OTRO_SITIO;
  const hueco = huecoDe({ origen }, elegibles) ?? (otroSitio ? elegibles.find((h) => (h.ubicacionId ?? "") === l.ubicacionId && (h.lote ?? "") === l.lote.trim()) : undefined);
  const servible = elegibles.filter((h) => h.estado !== "Caducado" && !h.retenido && (lote === null || h.lote === lote));
  const disponible = huecos === null ? null : hueco ? hueco.cantidad : servible.reduce((t, h) => t + h.cantidad, 0);
  const puesta = numero(l.cantidad);
  const falta = !entrada && !contado && disponible !== null && puesta !== null && puesta > disponible;
  const yaNo = origen !== "" && !otroSitio && lote === null && huecos !== null && !hueco;
  const escribir = (campo: "lote" | "caducidad" | "fabricado" | "loteProveedor" | "coste" | "observaciones" | "ubicacionId") => (e: { target: { value: string } }) => onCambio({ [campo]: e.target.value });
  const columnas = entrada ? 8 : contado ? 7 : traspaso ? 5 + Number(destinos.length > 0) : 6;

  const ubicacion = (vacio: string) => (
    <select aria-label={`Ubicación línea ${n}`} value={l.ubicacionId} onChange={escribir("ubicacionId")}>
      <option value="">{vacio}</option>
      {ubicacionesDeEntrada(ubicaciones).map((u) => <option key={u.id} value={u.id}>{nombreUbicacion(u)}</option>)}
    </select>
  );
  const cantidad = (
    <input className="num" type="number" step="any" min="0" aria-label={`${datosTipo(tipo).cantidad}, línea ${n}`} aria-invalid={falta || undefined} autoFocus={enfocar} value={l.cantidad}
      onChange={(e) => onCambio({ cantidad: e.target.value })}
      onKeyDown={(e) => {
        if (e.key !== "Enter") return;
        e.preventDefault();
        onSeguir();
      }} />
  );

  return (
    <tbody>
      <tr>
        <td data-titulo="Artículo"><strong>{l.articulo?.nombre}</strong><span className="dato-menor mono">{l.articulo?.referencia}</span></td>
        {entrada ? (
          <>
            <td data-titulo={datosTipo(tipo).cantidad} className="num"><span className="cantidad-unidad">{cantidad}<span>{unidad && unidadPara(puesta ?? 0, unidad)}</span></span></td>
            <td data-titulo={deSerie ? "Números de serie" : "Lote"}>
              {deSerie ? <textarea className="mono" rows={2} aria-label={`Números de serie línea ${n}`} value={l.lote} onChange={escribir("lote")} />
                : conLotes && <input className="mono" maxLength={80} aria-label={`Lote línea ${n}`} value={l.lote} onChange={escribir("lote")} />}
            </td>
            <td data-titulo="Caducidad">{conLotes && <input type="date" aria-label={`Caducidad línea ${n}`} value={l.caducidad} onChange={escribir("caducidad")} />}</td>
            <td data-titulo="Ubicación">{ubicaciones.length > 0 && ubicacion("La del artículo")}</td>
            <td data-titulo="Coste" className="num"><input className="num" type="number" step="any" min="0" aria-label={`Coste línea ${n}`} value={l.coste} onChange={escribir("coste")} /></td>
            <td data-titulo="Valor" className="num">{importe !== null && eur(importe)}</td>
          </>
        ) : (
          <>
            <td data-titulo={contado ? "Qué se ha contado" : "De dónde"}>
              <select className="de-donde" aria-label={`${contado ? "Qué se ha contado" : "De dónde"}, línea ${n}`} value={origen} onChange={(e) => onCambio({ origen: e.target.value, ubicacionId: "", lote: "" })}>
                <option value={DE_DONDE_TOQUE}>{contado ? "Sin elegir" : "De donde toque"}</option>
                {lote !== null && <option value={origenDeLote(lote)}>Lote {lote}, de donde haya</option>}
                {elegibles.map((h) => <option key={claveHueco(h)} value={claveHueco(h)}>{describirHueco(h, unidad)}</option>)}
                {yaNo && <option value={origen}>{[ubicaciones.find((u) => u.id === l.ubicacionId)?.codigo, l.lote && `lote ${l.lote}`].filter(Boolean).join(" · ") || "Sin ubicación"}: no hay</option>}
                {contado && <option value={OTRO_SITIO}>{huecos?.length === 0 && ubicaciones.length === 0 && !conLotes ? "Todo el almacén" : "Otro sitio u otro lote"}</option>}
              </select>
              {otroSitio && (ubicaciones.length > 0 || conLotes) && (
                <div className="otro-sitio">
                  {ubicaciones.length > 0 && ubicacion("Sin ubicación")}
                  {conLotes && <label>Lote <input className="mono" maxLength={80} aria-label={`Lote línea ${n}`} value={l.lote} onChange={escribir("lote")} /></label>}
                </div>
              )}
            </td>
            {contado && <td data-titulo="Había" className="num">{huecos !== null && origen !== "" && cantidadCon(hueco?.cantidad ?? 0, unidad)}</td>}
            <td data-titulo={datosTipo(tipo).cantidad} className="num"><span className="cantidad-unidad">{cantidad}<span>{unidad && unidadPara(puesta ?? 0, unidad)}</span></span></td>
            {traspaso ? destinos.length > 0 && (
              <td data-titulo="Dónde se deja">
                <select aria-label={`Dónde se deja, línea ${n}`} value={l.destinoId} onChange={(e) => onCambio({ destinoId: e.target.value })}>
                  <option value="">{mismoAlmacen ? "Sin elegir" : "La del artículo"}</option>
                  {destinos.map((u) => <option key={u.id} value={u.id}>{nombreUbicacion(u)}</option>)}
                </select>
              </td>
            ) : contado
              ? <td data-titulo="Diferencia" className={puesta !== null && puesta < (hueco?.cantidad ?? 0) ? "num neg" : "num"}>{huecos !== null && origen !== "" && puesta !== null && diferencia(puesta - (hueco?.cantidad ?? 0), unidad)}</td>
              : <td data-titulo="Valor" className="num">{importe !== null && eur(importe)}</td>}
          </>
        )}
        <td className="acciones-fila">
          <button type="button" className="btn small ghost" aria-expanded={mas} aria-label={`Más datos de la línea ${n}`} onClick={() => setMas((v) => !v)}>Más</button>
          <button type="button" className="btn small ghost" onClick={onQuitar} aria-label={`Quitar línea ${n}`}>Quitar</button>
        </td>
      </tr>
      {(falta || yaNo) && (
        <tr className="notas-linea"><td colSpan={columnas}><span className="mal">
          {yaNo ? "De ahí ya no queda nada: elige otro sitio."
            : disponible ? `Solo hay ${cantidadCon(disponible, unidad)}${elegibles.length > servible.length && !hueco ? " sin contar lo caducado ni lo bloqueado, que hay que elegirlo" : ""}.`
              : elegibles.length > 0 ? "Lo que hay está caducado o bloqueado: elige de dónde sacarlo." : "No hay nada en este almacén."}
        </span></td></tr>
      )}
      {mas && (
        <tr className="notas-linea">
          <td colSpan={columnas}>
            <div className="mas-de-linea">
              {entrada && conLotes && (
                <>
                  <label>Fabricado el <input type="date" aria-label={`Fabricado el, línea ${n}`} value={l.fabricado} onChange={escribir("fabricado")} /></label>
                  {!deSerie && <label>Lote del proveedor <input className="mono" maxLength={80} aria-label={`Lote del proveedor línea ${n}`} value={l.loteProveedor} onChange={escribir("loteProveedor")} /></label>}
                </>
              )}
              <label className="larga">Observaciones <input maxLength={200} aria-label={`Observaciones línea ${n}`} value={l.observaciones} onChange={escribir("observaciones")} /></label>
            </div>
          </td>
        </tr>
      )}
    </tbody>
  );
}

function diferencia(n: number, unidad?: string | null) {
  const d = Math.round(n * 1000) / 1000;
  return d === 0 ? "Cuadra" : `${d > 0 ? "+" : ""}${cantidadCon(d, unidad)}`;
}
