import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import {
  cuerpoCalculo, GRUPOS_LINEAS, modosDe, nombreValor, PARTIDAS, REDONDEOS_VENTA, type FormularioCalculo, type GrupoLineas, type LineaCalculada, type PartidaCalculo, type PrecioCalculado, type PreciosCalculados,
} from "../lib/calculoPrecios";
import type { Familia } from "../lib/familias";
import { useMarcas } from "../lib/marcas";
import { fecha } from "../lib/format";
import { cuantosPrecios } from "../lib/preciosCompra";
import { enDivisa } from "../lib/proveedoresArticulo";
import { porUnidad, textoPrecio, type LineaPrecios, type Partida, type Tarifa } from "../lib/tarifas";
import { cantidadCon } from "../lib/unidades";
import { Modal } from "./Modal";
import { hoyIso } from "../lib/hoy";

const LINEAS_VISIBLES = 200;

interface Props {
  /** En qué están escritos los precios. `id`: la propia tarifa, que no puede ser la de partida. */
  tarifa: Pick<Tarifa, "divisa" | "preciosConIva"> & { id?: string };
  lineas: LineaPrecios[];
  /** Las que quedan a la vista si la lista está filtrada. */
  visibles: LineaPrecios[] | null;
  familias: Familia[];
  /** En los precios especiales: la tarifa que se le aplicaría. */
  tarifaBase?: string | null;
  partida?: Partida;
  /** Calcula los precios; con `previsualizar` solo dice cómo quedan. */
  calcular: (cuerpo: object) => Promise<PreciosCalculados>;
  onCerrar: () => void;
  onAplicados: (mensaje: string) => void;
}

/** Pone precio a muchos artículos a la vez: desde el que tienen, la ficha, otra tarifa o el coste, con un porcentaje, un importe o un margen. Enseña cómo quedan antes de guardarlos. */
export function CalcularPreciosVenta({ tarifa, lineas, visibles, familias, tarifaBase, partida = "Ficha", calcular, onCerrar, onAplicados }: Props) {
  const [f, setF] = useState<FormularioCalculo>(() => ({
    alcance: visibles ? "visibles" : lineas.length > 0 ? "conPrecio" : "todos", familiaId: "", marcaId: "", partida: lineas.length > 0 ? "Suyo" : "Coste", tarifaBaseId: tarifaBase ?? "",
    modo: lineas.length > 0 ? "Porcentaje" : "Margen", valor: "", redondeo: 0, haciaArriba: false, desde: hoyIso(), hasta: "",
  }));
  const [tarifas, setTarifas] = useState<Tarifa[]>([]);
  const marcas = (useMarcas() ?? []).filter((m) => m.articulos > 0);
  const [previo, setPrevio] = useState<PreciosCalculados | null>(null);
  const [error, setError] = useState("");
  const poner = (cambio: Partial<FormularioCalculo>) => setF((antes) => ({ ...antes, ...cambio }));

  useEffect(() => {
    api.get<Tarifa[]>("/tarifas").then((l) => setTarifas((Array.isArray(l) ? l : []).filter((t) => t.activa && t.id !== tarifa.id))).catch(() => setTarifas([]));
  }, [tarifa.id]);

  function partirDe(nueva: PartidaCalculo) {
    const modos = modosDe(nueva).map((m) => m.valor);
    // Los que no tienen precio no pueden partir del suyo.
    poner({ partida: nueva, modo: modos.includes(f.modo) ? f.modo : nueva === "Suyo" ? "Porcentaje" : modos.includes("Margen") ? "Margen" : "Porcentaje", ...(nueva === "Suyo" && f.alcance === "todos" ? { alcance: "conPrecio" as const } : {}) });
  }

  const pedido = cuerpoCalculo(f, (visibles ?? []).map((l) => l.id));
  const cuerpo = "cuerpo" in pedido ? JSON.stringify(pedido.cuerpo) : null;
  const motivo = "motivo" in pedido ? pedido.motivo : "";

  // Se calcula un momento después del último cambio.
  useEffect(() => {
    setPrevio(null);
    setError("");
    if (!cuerpo) return;
    let vivo = true;
    const espera = setTimeout(() => {
      calcular({ ...JSON.parse(cuerpo), previsualizar: true })
        .then((r) => vivo && setPrevio(r))
        .catch((e: Error) => vivo && setError(e.message || "No se pudieron calcular los precios."));
    }, 300);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cuerpo]);

  async function guardar() {
    if (!cuerpo) throw new Error(motivo || "Indica cómo se calculan los precios.");
    if (error) throw new Error(error);
    if (previo && previo.cambian === 0) throw new Error("Con estos datos no cambia ningún precio.");
    const r = await calcular({ ...JSON.parse(cuerpo), previsualizar: false });
    onAplicados(`${r.cambian === 1 ? "Puesto" : "Puestos"} ${cuantosPrecios(r.cambian)}.${r.conError > 0 ? ` ${r.conError} no se ${r.conError === 1 ? "ha podido calcular y se queda como estaba" : "han podido calcular y se quedan como estaban"}.` : ""}`);
  }

  const conValor = f.modo !== "MargenFamilia";
  const conRedondeo = f.modo !== "Descuento";
  return (
    <Modal titulo="Calcular precios" ancho={1000} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={previo && previo.cambian > 0 ? `Poner ${cuantosPrecios(previo.cambian)}` : "Poner precios"}>
      <div className="cabecera-pedido">
        <div className="ancha">
          <label htmlFor="cv_alcance">Qué artículos</label>
          <select id="cv_alcance" value={f.alcance} onChange={(e) => {
            const alcance = e.target.value as FormularioCalculo["alcance"];
            poner({ alcance, ...(alcance === "todos" && f.partida === "Suyo" ? { partida: "Coste" as const, modo: "Margen" as const, valor: "" } : {}) });
          }}>
            {visibles && <option value="visibles">Los {visibles.length} que se ven en la lista</option>}
            {lineas.length > 0 && <option value="conPrecio">Los que ya tienen precio</option>}
            <option value="todos">Todos los que se venden, tengan precio o no</option>
          </select>
        </div>
        {f.alcance !== "visibles" && marcas.length > 0 && (
          <div className="ancha">
            <label htmlFor="cv_marca">Marca</label>
            <select id="cv_marca" value={f.marcaId} onChange={(e) => poner({ marcaId: e.target.value })}>
              <option value="">Todas</option>
              {marcas.map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
            </select>
          </div>
        )}
        {f.alcance !== "visibles" && (
          <div className="ancha">
            <label htmlFor="cv_familia">Familia</label>
            <select id="cv_familia" value={f.familiaId} onChange={(e) => poner({ familiaId: e.target.value })}>
              <option value="">Todas</option>
              {familias.filter((x) => x.activo).map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
            </select>
          </div>
        )}
        <div className="ancha">
          <label htmlFor="cv_partida">Partir de</label>
          <select id="cv_partida" value={f.partida} onChange={(e) => partirDe(e.target.value as PartidaCalculo)}>
            {PARTIDAS.filter((p) => p.valor !== "Suyo" || lineas.length > 0).map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}
          </select>
        </div>
        {f.partida === "OtraTarifa" && (
          <div className="ancha">
            <label htmlFor="cv_tarifa">Tarifa</label>
            <select id="cv_tarifa" value={f.tarifaBaseId} onChange={(e) => poner({ tarifaBaseId: e.target.value })}>
              <option value="">Elegir</option>
              {tarifas.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
            </select>
          </div>
        )}
      </div>
      <div className="modo-precios">
        <div className="segmentado" role="group" aria-label="Cómo se calculan">
          {modosDe(f.partida).map((m) => (
            <button key={m.valor} type="button" className={f.modo === m.valor ? "activo" : ""} aria-pressed={f.modo === m.valor} onClick={() => poner({ modo: m.valor, valor: "" })}>{m.nombre}</button>
          ))}
        </div>
      </div>
      <div className="cabecera-pedido">
        {conValor && (
          <div>
            <label htmlFor="cv_valor">{nombreValor(f.modo)}</label>
            <input id="cv_valor" inputMode="decimal" autoFocus value={f.valor} aria-invalid={motivo === "Escribe un número."} onChange={(e) => poner({ valor: e.target.value })} />
          </div>
        )}
        {conRedondeo && (
          <div>
            <label htmlFor="cv_redondeo">Redondeo</label>
            <select id="cv_redondeo" value={f.redondeo} onChange={(e) => poner({ redondeo: Number(e.target.value) })}>
              {REDONDEOS_VENTA.map((r, i) => <option key={r.nombre} value={i}>{r.nombre}</option>)}
            </select>
          </div>
        )}
        <div>
          <label htmlFor="cv_desde">Desde</label>
          <input id="cv_desde" type="date" value={f.desde} onChange={(e) => poner({ desde: e.target.value })} />
        </div>
        <div>
          <label htmlFor="cv_hasta" title="Con fecha de fin es una oferta: al acabar vuelven los de antes">Hasta</label>
          <input id="cv_hasta" type="date" value={f.hasta} min={f.desde} onChange={(e) => poner({ hasta: e.target.value })} />
        </div>
      </div>
      {conRedondeo && REDONDEOS_VENTA[f.redondeo].multiplo > 0 && (
        <label className="casilla">
          <input type="checkbox" checked={f.haciaArriba} onChange={(e) => poner({ haciaArriba: e.target.checked })} />
          Redondear siempre hacia arriba
        </label>
      )}
      <p className="nota-precios">
        {[
          (f.modo === "Porcentaje" || f.modo === "Importe") && "Para bajarlos, pon el valor en negativo.",
          f.modo === "MargenFamilia" && "Cada artículo, con el margen objetivo de su familia.",
          f.partida !== "Suyo" && tarifa.preciosConIva && "Los precios llevan IVA: se suma el de cada artículo.",
          f.partida !== "Suyo" && tarifa.divisa !== "EUR" && `Se pasan a ${tarifa.divisa} con el cambio de ese día.`,
          f.hasta ? "Es una oferta: al acabar vuelven los de antes." : "Los precios anteriores quedan en el histórico.",
        ].filter(Boolean).join(" ")}
      </p>
      {(error || motivo) && <p className="aviso error" role="alert">{error || motivo}</p>}
      {cuerpo && !previo && !error && <p className="vacio-ficha">Calculando…</p>}
      {previo && <PreciosQueQuedan previo={previo} pedido={f.desde} divisa={tarifa.divisa} partida={partida} />}
    </Modal>
  );
}

function PreciosQueQuedan({ previo, pedido, divisa, partida }: { previo: PreciosCalculados; pedido: string; divisa: string; partida: Partida }) {
  const [grupo, setGrupo] = useState<GrupoLineas | null>(null);
  const [todas, setTodas] = useState(false);
  const elegidas = grupo ? previo.lineas.filter(GRUPOS_LINEAS.find((g) => g.valor === grupo)!.es) : previo.lineas;
  const visibles = todas ? elegidas : elegidas.slice(0, LINEAS_VISIBLES);
  const conPartida = previo.lineas.some((l) => l.partida !== null);
  if (previo.lineas.length === 0) return <p className="vacio-ficha">No hay artículos que calcular.</p>;
  return (
    <>
      <h3 className="seccion-ficha">
        {previo.cambian === 0 ? "No cambia ningún precio" : previo.cambian === 1 ? "Cómo queda el precio" : `Cómo quedan los ${previo.cambian} precios`}
        {previo.nuevas > 0 && ` · ${previo.nuevas} no ${previo.nuevas === 1 ? "tenía" : "tenían"}`}
      </h3>
      <div className="segmentado separado" role="group" aria-label="Precios calculados">
        <button type="button" className={grupo === null ? "activo" : ""} aria-pressed={grupo === null} onClick={() => setGrupo(null)}>Todos <span className="cuenta">{previo.lineas.length}</span></button>
        {GRUPOS_LINEAS.map((g) => ({ ...g, cuantas: previo.lineas.filter(g.es).length })).filter((g) => g.cuantas > 0).map((g) => (
          <button key={g.valor} type="button" className={grupo === g.valor ? "activo" : ""} aria-pressed={grupo === g.valor} onClick={() => setGrupo(g.valor)}>{g.nombre} <span className="cuenta">{g.cuantas}</span></button>
        ))}
      </div>
      <div className="tabla-desplazable previo-precios">
        <table className="tabla-ficha tabla-riesgo" aria-label="Cómo quedan los precios">
          <thead>
            <tr><th>Artículo</th><th>Cantidad</th>{conPartida && <th className="num">Se parte de</th>}<th className="num">Ahora</th><th className="num">Queda</th><th className="num">Margen</th><th>Desde</th></tr>
          </thead>
          <tbody>{visibles.map((l) => <FilasCalculadas key={`${l.ambito}|${l.productoId ?? l.familiaId ?? ""}`} l={l} pedido={pedido} divisa={divisa} partida={partida} conPartida={conPartida} />)}</tbody>
        </table>
        {visibles.length < elegidas.length && <button type="button" className="btn small secondary" onClick={() => setTodas(true)}>Ver los {elegidas.length}</button>}
      </div>
    </>
  );
}

function FilasCalculadas({ l, pedido, divisa, partida, conPartida }: { l: LineaCalculada; pedido: string; divisa: string; partida: Partida; conPartida: boolean }) {
  // «10,00 € −5 %», y debajo en qué queda.
  const precio = (p: PrecioCalculado) => <>{textoPrecio(p, divisa, partida)}{p.descuento !== 0 && p.neto !== null && <span className="detalle-cliente">{enDivisa(p.neto, divisa)}</span>}</>;
  const nombre = (
    <td className="texto" rowSpan={Math.max(1, l.tramos.length)}>
      {l.codigo && <span className="mono">{l.codigo} </span>}{l.nombre}
      {l.ambito === "Familia" && <span className="pill info marca-baja">Familia</span>}
      {l.error && <span className="detalle-cliente mal">{l.error}</span>}
      {l.avisos.map((a) => <span key={a} className="detalle-cliente mal">{a}</span>)}
    </td>
  );
  if (l.tramos.length === 0) return <tr>{nombre}<td colSpan={conPartida ? 6 : 5} /></tr>;
  return (
    <>
      {l.tramos.map((t, i) => (
        <tr key={t.cantidadDesde}>
          {i === 0 && nombre}
          <td data-titulo="Cantidad">{t.cantidadDesde > 0 ? `${cantidadCon(t.cantidadDesde)} o más` : l.tramos.length > 1 ? `Menos de ${cantidadCon(l.tramos[1].cantidadDesde)}` : "Cualquiera"}</td>
          {conPartida && <td className="num" data-titulo="Se parte de">{i === 0 && l.partida !== null ? enDivisa(l.partida, divisa) : "—"}</td>}
          <td className="num" data-titulo="Ahora">{t.antes ? precio(t.antes) : "—"}</td>
          <td className="num" data-titulo="Queda"><strong>{precio(t.despues)}</strong>{i === 0 && l.ambito === "Articulo" && <span className="detalle-cliente">por {porUnidad(l.unidad, l.precioPor)}</span>}</td>
          <td className="num" data-titulo="Margen">{t.margen === null ? "—" : <span className={t.margen < 0 ? "neg" : undefined}>{t.margen.toLocaleString("es-ES")} %</span>}</td>
          <td data-titulo="Desde">{l.desde ? <span className={l.desde !== pedido ? "mal" : undefined}>{fecha(l.desde)}</span> : "No cambia"}</td>
        </tr>
      ))}
    </>
  );
}
