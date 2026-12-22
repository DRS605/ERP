import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/cartasPorte";
import { fecha } from "../lib/format";
import { articulos, cuantosPrecios, MODOS, porUnidad, REDONDEOS, type CambioDePrecios, type ModoCambio, type PrecioConDescuentos, type PreciosModificados } from "../lib/preciosCompra";
import { textoDescuento } from "../lib/pedidosCompra";
import { enDivisa } from "../lib/proveedoresArticulo";
import { numeroDeTexto } from "../lib/tabla";
import { cantidadCon } from "../lib/unidades";
import { Modal } from "./Modal";

interface Props {
  /** Los precios elegidos en la lista. */
  condiciones: { productoId: string; proveedorId: string; proveedor: string }[];
  onCerrar: () => void;
  onAplicado: (mensaje: string) => void;
}

/** Cambio en bloque de los precios elegidos: porcentaje, importe o descuentos desde un día. Enseña cómo quedan antes de guardarlos. */
export function ModificarPreciosCompra({ condiciones, onCerrar, onAplicado }: Props) {
  const [modo, setModo] = useState<ModoCambio>("Porcentaje");
  const [valor, setValor] = useState("");
  const [valor2, setValor2] = useState("");
  const [desde, setDesde] = useState(hoyIso());
  const [hasta, setHasta] = useState("");
  const [redondeo, setRedondeo] = useState(0);
  const [costeFicha, setCosteFicha] = useState(true);
  const [previo, setPrevio] = useState<PreciosModificados | null>(null);
  const [error, setError] = useState("");

  const numero = valor.trim() ? numeroDeTexto(valor) : null;
  const numero2 = valor2.trim() ? numeroDeTexto(valor2) : 0;
  const mal = (valor.trim() && numero === null) || numero2 === null;
  // Un descuento 0 sí es un cambio (quitarlos); subir un 0 % no.
  const completo = !!desde && numero !== null && numero2 !== null && (modo === "Descuentos" || numero !== 0);
  const variosProveedores = new Set(condiciones.map((c) => c.proveedorId)).size > 1;
  const nombreProveedor = (id: string) => (variosProveedores ? condiciones.find((c) => c.proveedorId === id)?.proveedor ?? null : null);
  const cuerpo = completo
    ? JSON.stringify({ condiciones: condiciones.map(({ productoId, proveedorId }) => ({ productoId, proveedorId })), modo, valor: numero, valor2: modo === "Descuentos" ? numero2 : 0, desde, hasta: hasta || null, redondeo: modo === "Descuentos" ? 0 : redondeo, costeFicha: costeFicha && !hasta })
    : null;

  // Se calcula un momento después del último cambio.
  useEffect(() => {
    setPrevio(null);
    setError("");
    if (!cuerpo) return;
    let vivo = true;
    const espera = setTimeout(() => {
      api.post<PreciosModificados>("/precios-compra/modificar", { ...JSON.parse(cuerpo), previsualizar: true })
        .then((r) => vivo && setPrevio(r))
        .catch((e: Error) => vivo && setError(e.message || "No se pudieron calcular los precios."));
    }, 300);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [cuerpo]);

  async function guardar() {
    if (!cuerpo) throw new Error("Indica cuánto cambian los precios.");
    if (previo && previo.cambian === 0) throw new Error("Con estos datos no cambia ningún precio.");
    const r = await api.post<PreciosModificados>("/precios-compra/modificar", { ...JSON.parse(cuerpo), previsualizar: false });
    onAplicado(`${r.cambian === 1 ? "Cambiado" : "Cambiados"} ${cuantosPrecios(r.cambian)}.${r.costesFicha > 0 ? ` Coste de la ficha cambiado en ${articulos(r.costesFicha)}.` : ""}`);
  }

  return (
    <Modal titulo={`Modificar ${cuantosPrecios(condiciones.length)}`} ancho={900} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={previo && previo.cambian > 0 ? `Cambiar ${cuantosPrecios(previo.cambian)}` : "Cambiar precios"}>
      <div className="modo-precios">
        <div className="segmentado" role="group" aria-label="Qué cambia">
          {MODOS.map((m) => (
            <button key={m.valor} type="button" className={modo === m.valor ? "activo" : ""} aria-pressed={modo === m.valor} onClick={() => { setModo(m.valor); setValor(""); setValor2(""); }}>{m.nombre}</button>
          ))}
        </div>
      </div>
      <div className="cabecera-pedido">
        <div>
          <label htmlFor="mp_valor">{modo === "Porcentaje" ? "Subida (%)" : modo === "Importe" ? "Subida por unidad del precio" : "Descuento (%)"}</label>
          <input id="mp_valor" inputMode="decimal" autoFocus value={valor} aria-invalid={!!valor.trim() && numero === null} onChange={(e) => setValor(e.target.value)} />
        </div>
        {modo === "Descuentos" ? (
          <div>
            <label htmlFor="mp_valor2">Segundo descuento (%)</label>
            <input id="mp_valor2" inputMode="decimal" value={valor2} aria-invalid={numero2 === null} onChange={(e) => setValor2(e.target.value)} />
          </div>
        ) : (
          <div>
            <label htmlFor="mp_redondeo">Redondear a</label>
            <select id="mp_redondeo" value={redondeo} onChange={(e) => setRedondeo(Number(e.target.value))}>
              {REDONDEOS.map((r) => <option key={r} value={r}>{r === 0 ? "Sin redondear" : `Múltiplos de ${r.toFixed(2).replace(".", ",")}`}</option>)}
            </select>
          </div>
        )}
        <div>
          <label htmlFor="mp_desde">Desde</label>
          <input id="mp_desde" type="date" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </div>
        <div>
          <label htmlFor="mp_hasta" title="Con fecha de fin es una oferta: al acabar vuelve la tarifa">Hasta</label>
          <input id="mp_hasta" type="date" value={hasta} min={desde} onChange={(e) => setHasta(e.target.value)} />
        </div>
      </div>
      <p className="nota-precios">
        {modo !== "Descuentos" && "Para bajarlos, pon el valor en negativo. "}
        {hasta ? "Es una oferta: al acabar vuelve la tarifa." : "Los precios anteriores quedan en el histórico."}
      </p>
      {!hasta && (
        <label className="casilla">
          <input type="checkbox" checked={costeFicha} onChange={(e) => setCosteFicha(e.target.checked)} />
          Cambiar también el precio de compra de la ficha si es el proveedor habitual
        </label>
      )}
      {(error || mal) && <p className="aviso error" role="alert">{error || "Escribe un número."}</p>}
      {previo && <CambiosDePrecios previo={previo} pedido={desde} proveedor={nombreProveedor} />}
    </Modal>
  );
}

const conDescuentos = (p: PrecioConDescuentos, divisa: string) => {
  const dto = textoDescuento(p.descuento, p.descuento2);
  return dto ? `${enDivisa(p.precio, divisa)} − ${dto} % = ${enDivisa(p.neto, divisa)}` : enDivisa(p.precio, divisa);
};

function CambiosDePrecios({ previo, pedido, proveedor }: { previo: PreciosModificados; pedido: string; proveedor: (id: string) => string | null }) {
  return (
    <>
      <h3 className="seccion-ficha">
        {previo.cambian === 0 ? "No cambia ningún precio" : previo.cambian === 1 ? "Cómo queda el precio" : `Cómo quedan los ${previo.cambian} precios`}
        {previo.conError > 0 && ` · ${previo.conError} no se ${previo.conError === 1 ? "puede" : "pueden"} cambiar`}
      </h3>
      <div className="tabla-desplazable previo-precios">
        <table className="tabla-ficha tabla-riesgo" aria-label="Cómo quedan los precios">
          <thead>
            <tr><th>Artículo</th><th>Cantidad</th><th className="num">Ahora</th><th className="num">Queda</th><th>Desde</th></tr>
          </thead>
          <tbody>
            {previo.lineas.map((l) => <FilasCambio key={`${l.productoId}|${l.proveedorId}`} l={l} pedido={pedido} proveedor={proveedor(l.proveedorId)} />)}
          </tbody>
        </table>
      </div>
    </>
  );
}

function FilasCambio({ l, pedido, proveedor }: { l: CambioDePrecios; pedido: string; proveedor: string | null }) {
  const nombre = (
    <td className="texto" rowSpan={Math.max(1, l.tramos.length)}>
      {l.referencia && <span className="mono">{l.referencia} </span>}{l.articulo}
      {proveedor && <span className="detalle-cliente">{proveedor}</span>}
      {l.error && <span className="detalle-cliente mal">{l.error}</span>}
      {l.avisos.map((a) => <span key={a} className="detalle-cliente mal">{a}</span>)}
    </td>
  );
  if (l.tramos.length === 0) return <tr>{nombre}<td colSpan={4} /></tr>;
  return (
    <>
      {l.tramos.map((t, i) => (
        <tr key={t.cantidadDesde}>
          {i === 0 && nombre}
          <td data-titulo="Cantidad">{t.cantidadDesde > 0 ? `${cantidadCon(t.cantidadDesde)} o más` : l.tramos.length > 1 ? `Menos de ${cantidadCon(l.tramos[1].cantidadDesde)}` : "Cualquiera"}</td>
          <td className="num" data-titulo="Ahora">{conDescuentos(t.antes, l.divisa)}</td>
          <td className="num" data-titulo="Queda"><strong>{conDescuentos(t.despues, l.divisa)}</strong>{i === 0 && <span className="detalle-cliente">por {porUnidad(l.precioPor, l.unidad)}</span>}</td>
          <td data-titulo="Desde">{l.desde ? <span className={l.desde !== pedido ? "mal" : undefined}>{fecha(l.desde)}</span> : "No cambia"}</td>
        </tr>
      ))}
    </>
  );
}
