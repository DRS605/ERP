import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { nombreValor, REDONDEOS_VENTA, type PartidaCalculo } from "../lib/calculoPrecios";
import type { Familia } from "../lib/familias";
import { eurPrecio, tantoPorCiento } from "../lib/format";
import { useMarcas } from "../lib/marcas";
import {
  cuantosArticulos, cuerpoPreciosFicha, GRUPOS_CAMBIADOS, modosFicha, partidasDe, type FormularioPreciosFicha, type GrupoCambiados, type PrecioCambiado, type PrecioFicha, type PreciosCambiados,
} from "../lib/margenes";
import { cuantosPrecios } from "../lib/preciosCompra";
import { Modal } from "./Modal";

const FILAS_VISIBLES = 200;

interface Props {
  /** Los marcados en la lista. */
  elegidos: string[];
  /** Los que se ven en la lista. */
  visibles: string[];
  familias: Familia[];
  familiaId?: string;
  marcaId?: string;
  onCerrar: () => void;
  onAplicados: (mensaje: string) => void;
}

/** Cambia el precio de venta o el de compra de la ficha de muchos artículos a la vez. Enseña cómo quedan antes de guardarlos. */
export function CambiarPreciosFicha({ elegidos, visibles, familias, familiaId = "", marcaId = "", onCerrar, onAplicados }: Props) {
  const [f, setF] = useState<FormularioPreciosFicha>(() => ({
    alcance: elegidos.length > 0 ? "elegidos" : visibles.length > 0 ? "visibles" : "todos", familiaId, marcaId, precio: "Venta", partida: "Coste", modo: "MargenFamilia", valor: "", redondeo: 0,
    haciaArriba: false, conIva: true, soloSubir: false,
  }));
  const marcas = (useMarcas() ?? []).filter((m) => m.articulos > 0);
  const [previo, setPrevio] = useState<PreciosCambiados | null>(null);
  const [error, setError] = useState("");
  const poner = (cambio: Partial<FormularioPreciosFicha>) => setF((antes) => ({ ...antes, ...cambio }));

  function partirDe(precio: PrecioFicha, partida: PartidaCalculo) {
    const modos = modosFicha(precio, partida);
    poner({ precio, partida, modo: modos.some((m) => m.valor === f.modo) ? f.modo : modos[0].valor });
  }

  const pedido = cuerpoPreciosFicha(f, elegidos, visibles);
  const cuerpo = "cuerpo" in pedido ? JSON.stringify(pedido.cuerpo) : null;
  const motivo = "motivo" in pedido ? pedido.motivo : "";

  // Se calcula un momento después del último cambio.
  useEffect(() => {
    setPrevio(null);
    setError("");
    if (!cuerpo) return;
    let vivo = true;
    const espera = setTimeout(() => {
      api.post<PreciosCambiados>("/productos/precios", { ...JSON.parse(cuerpo), previsualizar: true })
        .then((r) => vivo && setPrevio(r))
        .catch((e: Error) => vivo && setError(e.message || "No se pudieron calcular los precios."));
    }, 300);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [cuerpo]);

  async function guardar() {
    if (!cuerpo) throw new Error(motivo || "Indica cómo se calculan los precios.");
    if (error) throw new Error(error);
    if (previo && previo.cambian === 0) throw new Error("Con estos datos no cambia ningún precio.");
    const r = await api.post<PreciosCambiados>("/productos/precios", { ...JSON.parse(cuerpo), previsualizar: false });
    onAplicados(`${r.cambian === 1 ? "Cambiado" : "Cambiados"} ${cuantosPrecios(r.cambian)}.${r.conError > 0 ? ` ${r.conError} no se ${r.conError === 1 ? "ha podido calcular y se queda como estaba" : "han podido calcular y se quedan como estaban"}.` : ""}`);
  }

  const conValor = f.modo !== "MargenFamilia";
  const venta = f.precio === "Venta";
  const redondea = REDONDEOS_VENTA[f.redondeo].multiplo > 0;
  return (
    <Modal titulo="Cambiar precios" ancho={960} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={previo && previo.cambian > 0 ? `Cambiar ${cuantosPrecios(previo.cambian)}` : "Cambiar precios"}>
      <div className="modo-precios">
        <div className="segmentado" role="group" aria-label="Qué precio">
          {([["Venta", "Precio de venta"], ["Compra", "Precio de compra"]] as const).map(([valor, nombre]) => (
            <button key={valor} type="button" className={f.precio === valor ? "activo" : ""} aria-pressed={f.precio === valor}
              onClick={() => partirDe(valor, partidasDe(valor).some((p) => p.valor === f.partida) ? f.partida : "UltimaCompra")}>{nombre}</button>
          ))}
        </div>
      </div>
      <div className="cabecera-pedido">
        <div className="ancha">
          <label htmlFor="pf_alcance">Qué artículos</label>
          <select id="pf_alcance" value={f.alcance} onChange={(e) => poner({ alcance: e.target.value as FormularioPreciosFicha["alcance"] })}>
            {elegidos.length > 0 && <option value="elegidos">{elegidos.length === 1 ? "El elegido" : `Los ${elegidos.length} elegidos`}</option>}
            {visibles.length > 0 && <option value="visibles">{visibles.length === 1 ? "El que se ve en la lista" : `Los ${visibles.length} que se ven en la lista`}</option>}
            <option value="todos">{venta ? "Todos los que se venden" : "Todos los que se compran"}</option>
          </select>
        </div>
        {f.alcance === "todos" && (
          <div className="ancha">
            <label htmlFor="pf_familia">Familia</label>
            <select id="pf_familia" value={f.familiaId} onChange={(e) => poner({ familiaId: e.target.value })}>
              <option value="">Todas</option>
              {familias.filter((x) => x.activo).map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
            </select>
          </div>
        )}
        {f.alcance === "todos" && marcas.length > 0 && (
          <div className="ancha">
            <label htmlFor="pf_marca">Marca</label>
            <select id="pf_marca" value={f.marcaId} onChange={(e) => poner({ marcaId: e.target.value })}>
              <option value="">Todas</option>
              {marcas.map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
            </select>
          </div>
        )}
        <div className="ancha">
          <label htmlFor="pf_partida">Partir de</label>
          <select id="pf_partida" value={f.partida} onChange={(e) => partirDe(f.precio, e.target.value as PartidaCalculo)}>
            {partidasDe(f.precio).map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}
          </select>
        </div>
      </div>
      <div className="modo-precios">
        <div className="segmentado" role="group" aria-label="Cómo se calculan">
          {modosFicha(f.precio, f.partida).map((m) => (
            <button key={m.valor} type="button" className={f.modo === m.valor ? "activo" : ""} aria-pressed={f.modo === m.valor} onClick={() => poner({ modo: m.valor, valor: "" })}>{m.nombre}</button>
          ))}
        </div>
      </div>
      <div className="cabecera-pedido">
        {conValor && (
          <div>
            <label htmlFor="pf_valor">{nombreValor(f.modo)}</label>
            <input id="pf_valor" inputMode="decimal" value={f.valor} aria-invalid={motivo === "Escribe un número."} onChange={(e) => poner({ valor: e.target.value })} />
          </div>
        )}
        <div>
          <label htmlFor="pf_redondeo">Redondeo</label>
          <select id="pf_redondeo" value={f.redondeo} onChange={(e) => poner({ redondeo: Number(e.target.value) })}>
            {REDONDEOS_VENTA.map((r, i) => <option key={r.nombre} value={i}>{r.nombre}</option>)}
          </select>
        </div>
      </div>
      {redondea && (
        <label className="casilla">
          <input type="checkbox" checked={f.haciaArriba} onChange={(e) => poner({ haciaArriba: e.target.checked })} />
          Redondear siempre hacia arriba
        </label>
      )}
      {venta && (redondea || f.modo === "Importe") && (
        <label className="casilla">
          <input type="checkbox" checked={f.conIva} onChange={(e) => poner({ conIva: e.target.checked })} />
          {redondea && f.modo === "Importe" ? "El importe y el redondeo, sobre el precio con IVA" : redondea ? "Redondear el precio con IVA" : "El importe, sobre el precio con IVA"}
        </label>
      )}
      <label className="casilla">
        <input type="checkbox" checked={f.soloSubir} onChange={(e) => poner({ soloSubir: e.target.checked })} />
        No bajar ninguno
      </label>
      <p className="nota-precios">
        {[
          (f.modo === "Porcentaje" || f.modo === "Importe") && "Para bajarlos, pon el valor en negativo.",
          f.modo === "MargenFamilia" && "Cada artículo, con el margen objetivo de su familia.",
          "Los precios anteriores quedan en el histórico de cada artículo.",
        ].filter(Boolean).join(" ")}
      </p>
      {(error || motivo) && <p className="aviso error" role="alert">{error || motivo}</p>}
      {cuerpo && !previo && !error && <p className="vacio-ficha">Calculando…</p>}
      {previo && <PreciosQueQuedan previo={previo} />}
    </Modal>
  );
}

function PreciosQueQuedan({ previo }: { previo: PreciosCambiados }) {
  const [grupo, setGrupo] = useState<GrupoCambiados | null>(null);
  const [todas, setTodas] = useState(false);
  // Los que cambian, primero; los que no se pueden calcular, al final.
  const orden = (a: PrecioCambiado) => (a.error ? 2 : a.cambia ? 0 : 1);
  const elegidas = (grupo ? previo.articulos.filter(GRUPOS_CAMBIADOS.find((g) => g.valor === grupo)!.es) : [...previo.articulos]).sort((a, b) => orden(a) - orden(b));
  const visibles = todas ? elegidas : elegidas.slice(0, FILAS_VISIBLES);
  const venta = previo.precio === "Venta";
  const conMargen = previo.articulos.some((a) => a.margen !== null);
  if (previo.articulos.length === 0) return <p className="vacio-ficha">No hay artículos que calcular.</p>;
  const importe = (sin: number, con: number) => <>{eurPrecio(sin)}{venta && <span className="detalle-cliente">{eurPrecio(con)} con IVA</span>}</>;
  return (
    <>
      <h3 className="seccion-ficha">{previo.cambian === 0 ? "No cambia ningún precio" : previo.cambian === 1 ? "Cómo queda el precio" : `Cómo quedan los ${previo.cambian.toLocaleString("es-ES")} precios`}</h3>
      <div className="segmentado separado" role="group" aria-label="Precios calculados">
        <button type="button" className={grupo === null ? "activo" : ""} aria-pressed={grupo === null} onClick={() => setGrupo(null)}>Todos <span className="cuenta">{previo.articulos.length}</span></button>
        {GRUPOS_CAMBIADOS.map((g) => ({ ...g, cuantas: previo.articulos.filter(g.es).length })).filter((g) => g.cuantas > 0).map((g) => (
          <button key={g.valor} type="button" className={grupo === g.valor ? "activo" : ""} aria-pressed={grupo === g.valor} onClick={() => setGrupo(g.valor)}>{g.nombre} <span className="cuenta">{g.cuantas}</span></button>
        ))}
      </div>
      <div className="tabla-desplazable previo-precios">
        <table className="tabla-ficha tabla-riesgo" aria-label="Cómo quedan los precios">
          <thead>
            <tr><th>Artículo</th><th className="num">Se parte de</th><th className="num">Ahora</th><th className="num">Queda</th>{conMargen && <th className="num">Margen</th>}</tr>
          </thead>
          <tbody>
            {visibles.map((a) => (
              <tr key={a.productoId}>
                <td className="texto">
                  {a.codigo && <span className="mono">{a.codigo} </span>}{a.nombre}
                  {a.error && <span className="detalle-cliente mal">{a.error}</span>}
                  {a.avisos.map((x) => <span key={x} className="detalle-cliente mal">{x}</span>)}
                </td>
                <td className="num" data-titulo="Se parte de">{a.partida === null ? "—" : eurPrecio(a.partida)}</td>
                <td className="num" data-titulo="Ahora">{importe(a.antes, a.antesConIva)}</td>
                <td className="num" data-titulo="Queda">{a.error ? "—" : a.cambia ? <strong>{importe(a.despues, a.despuesConIva)}</strong> : "Igual"}</td>
                {conMargen && <td className="num" data-titulo="Margen">{a.margen === null || a.error ? "—" : <span className={a.margen < 0 ? "neg" : undefined}>{tantoPorCiento(a.margen)}</span>}</td>}
              </tr>
            ))}
          </tbody>
        </table>
        {visibles.length < elegidas.length && <button type="button" className="btn small secondary" onClick={() => setTodas(true)}>Ver los {cuantosArticulos(elegidas.length)}</button>}
      </div>
    </>
  );
}
