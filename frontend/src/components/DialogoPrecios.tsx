import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { conIva, type Articulo } from "../lib/articulos";
import type { Familia } from "../lib/familias";
import { eurPrecio } from "../lib/format";
import { enDivisa } from "../lib/proveedoresArticulo";
import { mismaUnidad, unidadPara } from "../lib/unidades";
import {
  AMBITOS, clasesPrecio, comoQueda, conListaDesde, cuerpoPrecios, formularioPreciosDe, PROCESOS, precioConIva, precioNuevo, preciosDelDia,
  type AmbitoPrecio, type ClasePrecio, type FilaPrecioVenta, type FormularioPrecios, type LineaPrecios, type PrecioResuelto, type Tarifa,
} from "../lib/tarifas";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { Campo, SelectorMaestro } from "./Ficha";
import { Modal } from "./Modal";
import { hoyIso } from "../lib/hoy";

interface Props {
  titulo: string;
  tarifa: Pick<Tarifa, "divisa" | "preciosConIva">;
  /** Los precios que se cambian; null para poner unos nuevos. */
  linea: Pick<LineaPrecios, "ambito" | "productoId" | "familiaId" | "nombre" | "unidad" | "precioPor" | "precios"> | null;
  /** El artículo al que se le ponen, si ya se sabe. */
  productoId?: string;
  familias?: Familia[];
  soloLectura?: boolean;
  /** Se envía a la API con lo que se ha escrito; si falla, el diálogo sigue abierto con el error. */
  onGuardar: (datos: ReturnType<typeof cuerpoPrecios> & { productoId: string | null; familiaId: string | null }) => Promise<void>;
  onQuitar?: () => void;
  textoQuitar?: string;
  /** En los precios especiales: la tarifa sobre la que se aplica lo que no es un precio fijo (null: la de por defecto) y si su descuento se suma. */
  sobre?: { tarifaId: string | null; suma: boolean };
  onAbrirArticulo?: () => void;
  onCerrar: () => void;
}

/** Los precios de un artículo, de una familia o de todos: por fechas y por cantidad, fijos o a partir del de la ficha o del de la tarifa. */
export function DialogoPrecios({ titulo, tarifa, linea, productoId, familias = [], soloLectura, onGuardar, onQuitar, textoQuitar = "Quitar de la tarifa", sobre, onAbrirArticulo, onCerrar }: Props) {
  const [ambito, setAmbito] = useState<AmbitoPrecio>(linea?.ambito ?? "Articulo");
  const [articulo, setArticulo] = useState<Articulo | null>(null);
  const [familiaId, setFamiliaId] = useState(linea?.familiaId ?? "");
  const [form, setForm] = useState<FormularioPrecios>(() => (linea ? formularioPreciosDe(linea) : { unidad: "", precioPor: "1", precios: [precioNuevo("Precio")] }));
  const [error, setError] = useState("");
  const hoy = hoyIso();
  // Los que ya no valen se quedan fuera de la vista; cuáles son se decide al abrir, para que ninguno desaparezca al cambiar una fecha.
  const [anteriores] = useState(() => {
    const vale = preciosDelDia(form.precios, hoy)[0]?.desde;
    return new Set(form.precios.filter((p) => (vale !== undefined && p.desde < vale) || (p.hasta && p.hasta < hoy)).map((p) => p.clave));
  });
  const [conAnteriores, setConAnteriores] = useState(false);

  const idArticulo = linea?.productoId ?? productoId;
  useEffect(() => {
    if (!idArticulo) return;
    api.get<Articulo>(`/productos/${idArticulo}`).then((a) => setArticulo(a ?? null)).catch((e: Error) => setError(e.message));
  }, [idArticulo]);
  // Lo que cuesta con su tarifa, de donde parten los precios especiales que no son fijos.
  const [enTarifa, setEnTarifa] = useState<PrecioResuelto | null>(null);
  const deTarifa = sobre?.tarifaId;
  const especial = sobre !== undefined;
  useEffect(() => {
    setEnTarifa(null);
    if (!especial || !articulo) return;
    api.get<PrecioResuelto>(`/tarifas/resolver-precio?productoId=${articulo.id}${deTarifa ? `&tarifaId=${deTarifa}` : ""}`).then((p) => setEnTarifa(p ?? null)).catch(() => setEnTarifa(null));
  }, [especial, deTarifa, articulo]);

  const setPrecio = (clave: string, cambio: Partial<FilaPrecioVenta>) =>
    setForm((f) => ({ ...f, precios: f.precios.map((p) => (p.clave === clave ? { ...p, ...cambio, proceso: "Manual" } : p)) }));
  const deArticulo = ambito === "Articulo";
  const unidad = form.unidad || articulo?.unidad || "";
  const unidades = articulo ? [articulo.unidad, ...(articulo.unidades ?? []).map((u) => u.unidad)].filter((u, i, l) => l.findIndex((x) => mismaUnidad(x, u)) === i) : [unidad];
  const vigentes = preciosDelDia(form.precios, hoy);
  const visibles = form.precios.filter((p) => conAnteriores || !anteriores.has(p.clave));
  const clases = clasesPrecio(especial ? "Tarifa" : "Ficha").filter((c) => deArticulo || c.valor !== "Importe" || form.precios.some((p) => p.clase === "Importe") || tarifa.divisa === "EUR");
  const conColumnaQueda = deArticulo && !!articulo;

  function elegirAmbito(valor: AmbitoPrecio) {
    setAmbito(valor);
    // Un mismo precio para toda una familia es raro: se propone un descuento.
    setForm((f) => (f.precios.every((p) => !p.valor.trim()) ? { ...f, precios: [precioNuevo(valor === "Articulo" ? "Precio" : "Descuento")] } : f));
  }

  async function guardar() {
    if (deArticulo && !articulo) throw new Error("Selecciona el artículo.");
    if (ambito === "Familia" && !familiaId) throw new Error("Selecciona la familia.");
    const datos = cuerpoPrecios(form);
    await onGuardar({ ...datos, unidad: deArticulo ? datos.unidad : null, precioPor: deArticulo ? datos.precioPor : 1, productoId: deArticulo ? articulo!.id : null, familiaId: ambito === "Familia" ? familiaId : null });
  }

  return (
    <Modal titulo={titulo} ancho={1060} onGuardar={soloLectura ? undefined : guardar} onCerrar={onCerrar}>
      <fieldset className="sin-marco" disabled={soloLectura}>
        <div className="rejilla">
          {!linea && !productoId && (
            <>
              <Campo etiqueta="Para" id="pv_ambito" ancho={1}>
                <select id="pv_ambito" value={ambito} onChange={(e) => elegirAmbito(e.target.value as AmbitoPrecio)}>
                  {(Object.keys(AMBITOS) as AmbitoPrecio[]).map((a) => <option key={a} value={a}>{AMBITOS[a]}</option>)}
                </select>
              </Campo>
              {deArticulo && (
                <Campo etiqueta="Artículo" id="pv_articulo" ancho={4}>
                  {articulo ? (
                    <div className="elegido">
                      <span><span className="mono">{articulo.referencia}</span> {articulo.nombre}</span>
                      <button type="button" className="enlace" onClick={() => { setArticulo(null); setForm((f) => ({ ...f, unidad: "" })); }}>Cambiar</button>
                    </div>
                  ) : <BuscadorArticulo id="pv_articulo" uso="Venta" autoFocus onElegir={setArticulo} />}
                </Campo>
              )}
              {ambito === "Familia" && (
                <Campo etiqueta="Familia y sus subfamilias" id="pv_familia" ancho={4}>
                  <SelectorMaestro id="pv_familia" valor={familiaId} opciones={familias.map((f) => ({ id: f.id, nombre: f.rutaCompleta, activo: f.activo }))} onCambio={setFamiliaId} vacioTexto="Selecciona familia" />
                </Campo>
              )}
            </>
          )}
          {deArticulo && (
            <>
              <Campo etiqueta="El precio es por" id="pv_por" ancho={1}>
                <input id="pv_por" className="num" inputMode="decimal" value={form.precioPor} onChange={(e) => setForm((f) => ({ ...f, precioPor: e.target.value }))} />
              </Campo>
              <Campo etiqueta="Unidad" id="pv_unidad" ancho={1}>
                <select id="pv_unidad" value={unidad} onChange={(e) => setForm((f) => ({ ...f, unidad: e.target.value }))}>
                  {!unidades.some((u) => mismaUnidad(u, unidad)) && <option>{unidad}</option>}
                  {unidades.map((u) => <option key={u}>{u}</option>)}
                </select>
              </Campo>
              {articulo && (
                <p className="nota-campo nota-lado">
                  En su ficha: {eurPrecio(articulo.precioUnitario)} por {articulo.unidad}, {precioConIva(conIva(articulo.precioUnitario, articulo.porcentajeIva))} con IVA
                  {articulo.precioCompra > 0 && `; cuesta ${eurPrecio(articulo.precioCompra)}`}.
                  {enTarifa && enTarifa.origen !== "Catalogo" && ` Con la tarifa ${enTarifa.tarifaNombre}: ${eurPrecio(enTarifa.precio)}.`}
                  {onAbrirArticulo && <> <button type="button" className="enlace" onClick={onAbrirArticulo}>Abrir ficha</button></>}
                </p>
              )}
            </>
          )}
        </div>
        {error && <p className="ayuda-error" role="alert">{error}</p>}
        {visibles.length === 0 ? <p className="vacio-ficha">Sin precios.</p> : (
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-precios-proveedor" aria-label="Precios">
              <thead>
                <tr>
                  <th>Desde</th>
                  <th>Hasta</th>
                  <th className="num">A partir de{deArticulo && unidad ? ` (${unidadPara(2, unidad)})` : ""}</th>
                  <th>Valor</th>
                  <th className="num">Valor</th>
                  <th className="num">Dto. %</th>
                  {conColumnaQueda && <><th className="num">Precio neto{tarifa.preciosConIva ? " con IVA" : ""}</th><th className="num">Margen</th></>}
                  <th>Vigencia</th>
                  <th>Registrado</th>
                  {!soloLectura && <th aria-label="Acciones" />}
                </tr>
              </thead>
              <tbody>
                {visibles.map((p, i) => {
                  const n = i + 1;
                  const partida = enTarifa ? { precio: enTarifa.precioSinDescuento, descuento: enTarifa.descuentoPorcentaje, suma: sobre?.suma ?? true } : undefined;
                  // Sin saber el de su tarifa no se dice cómo queda lo que parte de él.
                  const queda = conColumnaQueda && (!especial || enTarifa || p.clase === "Precio") ? comoQueda(articulo, { ...form, unidad }, p, tarifa, partida) : null;
                  const simbolo = p.clase === "Precio" || p.clase === "Importe" ? (tarifa.divisa === "EUR" ? "€" : tarifa.divisa) : "%";
                  return (
                    <tr key={p.clave} className={anteriores.has(p.clave) ? "fila-apagada" : undefined}>
                      <td data-titulo="Desde"><input type="date" aria-label={`Desde, precio ${n}`} value={p.desde} onChange={(e) => setPrecio(p.clave, { desde: e.target.value })} /></td>
                      <td data-titulo="Hasta"><input type="date" aria-label={`Hasta, precio ${n}`} value={p.hasta} onChange={(e) => setPrecio(p.clave, { hasta: e.target.value })} /></td>
                      <td data-titulo="A partir de"><input className="num" inputMode="decimal" aria-label={`A partir de, precio ${n}`} value={p.cantidadDesde} onChange={(e) => setPrecio(p.clave, { cantidadDesde: e.target.value })} /></td>
                      <td data-titulo="Valor">
                        <select aria-label={`Tipo, precio ${n}`} value={p.clase} onChange={(e) => setPrecio(p.clave, { clase: e.target.value as ClasePrecio, descuento: "" })}>
                          {clases.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
                        </select>
                      </td>
                      <td data-titulo="Valor">
                        <span className="con-simbolo">
                          <input className="num" inputMode="decimal" aria-label={`Valor, precio ${n}`} value={p.valor} onChange={(e) => setPrecio(p.clave, { valor: e.target.value })} />
                          <span>{simbolo}</span>
                        </span>
                      </td>
                      <td data-titulo="Dto. %">
                        {(p.clase === "Precio" || p.clase === "Importe") && (
                          <input className="num" inputMode="decimal" aria-label={`Descuento, precio ${n}`} value={p.descuento} onChange={(e) => setPrecio(p.clave, { descuento: e.target.value })} />
                        )}
                      </td>
                      {conColumnaQueda && (
                        <>
                          <td data-titulo="Precio neto" className="num">{queda ? enDivisa(queda.neto, tarifa.divisa) : ""}</td>
                          <td data-titulo="Margen" className="num">{queda?.margen != null && <span className={queda.margen < 0 ? "neg" : undefined}>{queda.margen.toLocaleString("es-ES")} %</span>}</td>
                        </>
                      )}
                      <td data-titulo="Vigencia" className="col-vale">
                        {vigentes.some((v) => v.clave === p.clave) ? <span className="pill ok">Hoy</span> : p.desde > hoy ? <span className="pill info">Próximo</span> : "Vencido"}
                      </td>
                      <td data-titulo="Registrado" className="celda-precio">{PROCESOS[p.proceso]}</td>
                      {!soloLectura && (
                        <td className="acciones-fila">
                          <button type="button" className="btn small ghost" aria-label={`Quitar el precio ${n}`} onClick={() => setForm((f) => ({ ...f, precios: f.precios.filter((x) => x.clave !== p.clave) }))}>Quitar</button>
                        </td>
                      )}
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </fieldset>
      <div className="pie-lista">
        {!soloLectura && (
          <>
            {vigentes.length > 0 && vigentes[0].desde < hoy && linea && (
              <button type="button" className="btn small secondary" onClick={() => setForm((f) => ({ ...f, precios: conListaDesde(f.precios, hoy) }))}>Cambiar precios desde hoy</button>
            )}
            <button type="button" className="btn small secondary"
              onClick={() => setForm((f) => ({ ...f, precios: [...f.precios, precioNuevo(visibles[0]?.clase ?? (deArticulo ? "Precio" : "Descuento"), vigentes[0]?.desde ?? "")] }))}>+ Añadir precio</button>
            {onQuitar && <button type="button" className="btn small terciario peligro" onClick={onQuitar}>{textoQuitar}</button>}
          </>
        )}
        {anteriores.size > 0 && (
          <button type="button" className="enlace" onClick={() => setConAnteriores((v) => !v)}>
            {conAnteriores ? "Ocultar los precios anteriores" : anteriores.size === 1 ? "Ver 1 precio anterior" : `Ver ${anteriores.size} precios anteriores`}
          </button>
        )}
      </div>
      <p className="nota-campo" style={{ marginTop: 10 }}>Sin «Desde», el precio rige siempre. Con «Hasta» es una oferta y al finalizar se aplica el anterior.</p>
    </Modal>
  );
}
