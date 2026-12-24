import { useMemo, useState } from "react";
import type { Articulo } from "../lib/articulos";
import { api } from "../lib/cliente";
import type { MetodoRectificacion } from "../lib/facturas";
import { cantidad, fecha } from "../lib/format";
import { impuestosDeVenta, nombreImpuesto, type Impuesto } from "../lib/impuestos";
import { simboloDe, useDinero, useMonedaEnUso } from "../lib/moneda";
import { claveNueva, comoEsta, descuentoPorIva, factorDe, haCambiado, haCambiadoSuplido, importeEscrito, type FacturaPorRectificar, type FormularioRectificar, type LineaAnadida, type LineaEscrita, type LineaPorRectificar, type RectificacionPropuesta, type SuplidoAnadido } from "../lib/rectificar";
import { redondear } from "../lib/redondeo";
import type { PrecioResuelto } from "../lib/tarifas";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { SelectorIva } from "./SelectorIva";

interface Props {
  propuesta: RectificacionPropuesta;
  metodo: MetodoRectificacion;
  form: FormularioRectificar;
  onCambio: (cambio: (antes: FormularioRectificar) => FormularioRectificar) => void;
  impuestos: Impuesto[];
  /** Deja fuera una de las facturas. */
  onDejarFuera: (id: string) => void;
  /** Elegir más facturas del cliente, si se pueden corregir con la misma rectificativa. */
  onOtras?: () => void;
}

/** Cada factura como está hoy, para escribir cómo ha de quedar, y lo que se añade: algo que faltaba o un descuento. */
export function LineasPorRectificar({ propuesta, metodo, form, onCambio, impuestos, onDejarFuera, onOtras }: Props) {
  const { facturas, deTicket } = propuesta;
  const { dinero } = useDinero();
  const { divisa, aplicado } = useMonedaEnUso();
  const [busquedas, setBusquedas] = useState(0);
  const [ultima, setUltima] = useState("");
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const varias = facturas.length > 1;
  const simbolo = simboloDe(divisa);
  const todas = facturas.flatMap((f) => f.lineas);
  const nombreIva = nombreImpuesto([...todas.map((l) => l.codigoIva), ...form.anadidas.map((l) => l.codigoIva)]);
  /** El IVA con el que se facturó: el de una entrega sin IVA es el mismo para todo lo que lleve. */
  const variosIvas = new Set([...todas.map((l) => (form.escritas[l.id] ?? l).codigoIva), ...form.anadidas.filter((l) => !l.resta).map((l) => l.codigoIva)]).size > 1;
  const suIva = (articulo?: Articulo) => (articulo && !todas.every((l) => l.porcentajeIva === 0 && l.codigoIva === todas[0].codigoIva) ? articulo.codigoIva : todas[0]?.codigoIva ?? "");

  const escribir = (l: LineaPorRectificar, cambio: Partial<LineaEscrita>) => onCambio((f) => ({ ...f, escritas: { ...f.escritas, [l.id]: { ...(f.escritas[l.id] ?? comoEsta(l, deTicket)), ...cambio } } }));
  const dejarComoEstaban = (ids: string[]) => onCambio((f) => ({ ...f, escritas: Object.fromEntries(Object.entries(f.escritas).filter(([id]) => !ids.includes(id))) }));
  const ponerSuplido = (id: string, importe: string) => onCambio((f) => ({ ...f, suplidos: { ...f.suplidos, [id]: importe } }));
  const suplidosComoEstaban = (ids: string[]) => onCambio((f) => ({ ...f, suplidos: Object.fromEntries(Object.entries(f.suplidos).filter(([id]) => !ids.includes(id))) }));
  const cambiarSuplido = (clave: string, cambio: Partial<SuplidoAnadido>) => onCambio((f) => ({ ...f, suplidosNuevos: f.suplidosNuevos.map((s) => (s.clave === clave ? { ...s, ...cambio } : s)) }));
  const quitarTodo = (x: FacturaPorRectificar) => onCambio((f) => ({ ...f, suplidos: { ...f.suplidos, ...Object.fromEntries((x.suplidos ?? []).map((s) => [s.id, "0"])) }, escritas: { ...f.escritas, ...Object.fromEntries(x.lineas.map((l) => [l.id, { ...comoEsta(l, deTicket), cantidad: "0" }])) } }));
  const cambiarAnadida = (clave: string, cambio: Partial<LineaAnadida>) => onCambio((f) => ({ ...f, anadidas: f.anadidas.map((l) => (l.clave === clave ? { ...l, ...cambio } : l)) }));
  function anadir(mas: Partial<LineaAnadida>): string {
    const clave = claveNueva();
    onCambio((f) => ({ ...f, anadidas: [...f.anadidas, { clave, productoId: null, referencia: null, facturaId: mas.productoId && varias ? facturas[facturas.length - 1].id : "", resta: false, descripcion: "", cantidad: "1", precio: "", descuento: "", codigoIva: suIva(), ...mas }] }));
    setUltima(clave);
    return clave;
  }
  function anadirArticulo(a: Articulo) {
    const clave = anadir({ productoId: a.id, referencia: a.referencia, descripcion: a.nombre, codigoIva: suIva(a) });
    setBusquedas((n) => n + 1);
    // Sin precio, lo pone el servidor al emitirla: el del cliente el día de la factura.
    void api.post<PrecioResuelto[]>("/precios-venta", { clienteId: propuesta.clienteId, fecha: facturas[facturas.length - 1].fechaEmision, divisa, cambio: aplicado, lineas: [{ productoId: a.id, cantidad: 1 }] })
      .then(([p]) => {
        if (!p || p.faltaCambio) return;
        const precio = deTicket ? redondear(p.precioSinDescuento * (1 + a.porcentajeIva / 100)) : p.precioSinDescuento;
        onCambio((f) => ({ ...f, anadidas: f.anadidas.map((l) => (l.clave === clave && l.precio === "" ? { ...l, precio: String(precio), descuento: p.descuentoPorcentaje ? String(p.descuentoPorcentaje) : "", descripcion: l.descripcion === a.nombre ? p.delCliente?.nombre ?? a.nombre : l.descripcion } : l)) }));
      })
      .catch(() => undefined);
  }

  const cabecera = (primera: string) => (
    <thead>
      <tr>
        <th>{primera}</th>{primera !== "Artículo" && varias && <th>De la factura</th>}<th className="num">Cantidad</th><th className="num">{deTicket ? "Precio con IVA" : "Precio"}</th><th className="num">Dto. %</th><th>{nombreIva}</th>
        <th className="num">{deTicket ? "Importe" : "Base"}</th><th aria-label="Acciones" />
      </tr>
    </thead>
  );

  return (
    <>
      {facturas.map((x) => {
        const cambiadas = x.lineas.filter((l) => form.escritas[l.id] && haCambiado(l, form.escritas[l.id], deTicket, metodo));
        const suplidos = x.suplidos ?? [];
        const otros = suplidos.filter((s) => haCambiadoSuplido(form, s));
        const quedaAlgo = x.lineas.some((l) => Number((form.escritas[l.id] ?? l).cantidad) !== 0) || suplidos.some((s) => Number(form.suplidos[s.id] ?? s.importe) !== 0);
        return (
          <section key={x.id} aria-label={`Factura ${x.numero}`}>
            <div className="cabecera-corregida">
              <h3 className="seccion-ficha">{x.tipo === "Simplificada" ? "Ticket" : x.tipo === "Rectificativa" ? "Rectificativa" : "Factura"} <Enlace a={`/facturas/${x.id}`} className="mono">{x.numero}</Enlace> del {fecha(x.fechaEmision)}</h3>
              <span className="acciones-corregida">
                {quedaAlgo && <button type="button" className="btn small terciario" onClick={() => quitarTodo(x)}>Quitarlo todo</button>}
                {cambiadas.length + otros.length > 0 && <button type="button" className="btn small terciario" onClick={() => { dejarComoEstaban(x.lineas.map((l) => l.id)); suplidosComoEstaban(suplidos.map((s) => s.id)); }}>Dejarla como estaba</button>}
                {varias && <button type="button" className="btn small terciario" aria-label={`No corregir la ${x.numero}`} onClick={() => onDejarFuera(x.id)}>No corregir esta</button>}
              </span>
            </div>
            {x.correcciones.length > 0 && <p className="nota-corregida">Se facturaron {dinero(x.emitida.total)}. Está como la dejó{x.correcciones.length > 1 ? "n las rectificativas" : " la rectificativa"} {x.correcciones.map((c) => c.numero).join(", ")}: {dinero(x.importes.total)}.</p>}
            <div className="tabla-desplazable">
              <table className="tabla-ficha tabla-lineas" aria-label={`Cómo queda la ${x.numero}`}>
                {cabecera("Artículo")}
                <tbody>
                  {x.lineas.map((l) => {
                    const e = form.escritas[l.id] ?? comoEsta(l, deTicket);
                    const cambia = haCambiado(l, e, deTicket, metodo);
                    const quitada = Number(e.cantidad) === 0;
                    const importe = importeEscrito(e, factorDe(l, deTicket));
                    const antes = importeEscrito(comoEsta(l, deTicket), factorDe(l, deTicket));
                    return (
                      <tr key={l.id} className={cambia ? "linea-cambiada" : undefined}>
                        <td data-titulo="Artículo">
                          <div className="articulo-linea">
                            {metodo === "Sustitucion" ? <input aria-label={`Descripción de ${l.descripcion}`} maxLength={300} value={e.descripcion} onChange={(ev) => escribir(l, { descripcion: ev.target.value })} /> : <span className={quitada ? "linea-quitada" : undefined}>{l.descripcion}</span>}
                            {(l.albaranNumero || l.entregadoANombre || l.facturada !== l.cantidad) && (
                              <span className="dato-menor">{[l.albaranNumero && `Albarán ${l.albaranNumero}`, l.entregadoANombre && `Entregado a ${l.entregadoANombre}`, l.facturada !== l.cantidad && `Se facturaron ${cantidad(l.facturada)}`].filter(Boolean).join(" · ")}</span>
                            )}
                          </div>
                        </td>
                        <td data-titulo="Cantidad" className="num"><input type="number" step="any" min={0} className="num" aria-label={`Cantidad de ${l.descripcion}`} value={e.cantidad} onChange={(ev) => escribir(l, { cantidad: ev.target.value })} /></td>
                        <td data-titulo="Precio" className="num">
                          <span className="cantidad-unidad"><input type="number" step="any" className="num precio" aria-label={`Precio de ${l.descripcion}`} value={e.precio} onChange={(ev) => escribir(l, { precio: ev.target.value })} />{!deTicket && l.precioEnUnidadPrecio !== null && <span>/{l.unidadPrecio}</span>}</span>
                        </td>
                        <td data-titulo="Dto. %" className="num"><input type="number" step="any" min={0} max={100} className="num corto" aria-label={`Descuento de ${l.descripcion}`} value={e.descuento} onChange={(ev) => escribir(l, { descuento: ev.target.value })} /></td>
                        <td data-titulo="Impuesto"><SelectorIva corto valor={e.codigoIva} opciones={deVenta} nombre={`Impuesto de ${l.descripcion}`} onCambio={(codigoIva) => escribir(l, { codigoIva })} /></td>
                        <td data-titulo={deTicket ? "Importe" : "Base"} className="num">{dinero(importe)}{importe !== antes && <span className="dato-menor">Antes, {dinero(antes)}</span>}</td>
                        <td className="acciones-fila">
                          {cambia ? <button type="button" className="btn small ghost" aria-label={`Dejar ${l.descripcion} como estaba`} onClick={() => dejarComoEstaban([l.id])}>Deshacer</button>
                            : !quitada && <button type="button" className="btn small ghost" aria-label={`Quitar ${l.descripcion}`} onClick={() => escribir(l, { cantidad: "0" })}>Quitar</button>}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
            {suplidos.length > 0 && (
              <table className="tabla-ficha tabla-lineas suplidos-corregidos" aria-label={`Suplidos de la ${x.numero}`}>
                <thead><tr><th>Suplido</th><th>Factura o recibo</th><th className="num">Importe</th><th aria-label="Acciones" /></tr></thead>
                <tbody>
                  {suplidos.map((s) => {
                    const cambia = haCambiadoSuplido(form, s);
                    return (
                      <tr key={s.id} className={cambia ? "linea-cambiada" : undefined}>
                        <td data-titulo="Suplido">{s.concepto}</td>
                        <td data-titulo="Factura o recibo">{s.justificante}</td>
                        <td data-titulo="Importe" className="num"><input type="number" step="any" min={0} className="num" aria-label={`Importe del suplido ${s.concepto}`} value={form.suplidos[s.id] ?? String(s.importe)} onChange={(e) => ponerSuplido(s.id, e.target.value)} />{cambia && <span className="dato-menor">Antes, {dinero(s.importe)}</span>}</td>
                        <td className="acciones-fila">
                          {cambia ? <button type="button" className="btn small ghost" aria-label={`Dejar el suplido ${s.concepto} como estaba`} onClick={() => suplidosComoEstaban([s.id])}>Deshacer</button>
                            : s.importe !== 0 && <button type="button" className="btn small ghost" aria-label={`Quitar el suplido ${s.concepto}`} onClick={() => ponerSuplido(s.id, "0")}>Quitar</button>}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            )}
            {x.impuestoPlasticoAparte && <p className="nota-totales" role="note">El impuesto de los envases de plástico va en su línea y se calcula solo, con lo que quede.</p>}
          </section>
        );
      })}

      {onOtras && <p className="mas-facturas"><button type="button" className="btn small secondary" onClick={onOtras}>Corregir también otras facturas</button></p>}

      <section aria-label="Lo que se añade">
        <h3 className="seccion-ficha">Lo que se añade</h3>
        <div className="rejilla anadir-lineas">
          <Campo etiqueta="Un artículo que faltaba" id="rf_articulo" ancho={3}><BuscadorArticulo key={busquedas} id="rf_articulo" uso="Venta" clienteId={propuesta.clienteId ?? undefined} onElegir={anadirArticulo} /></Campo>
        </div>
        <div className="botones-lineas">
          <button type="button" className="btn small secondary" onClick={() => anadir({ resta: true, ...(variosIvas && { codigoIva: "" }) })}>Un descuento</button>
          <button type="button" className="btn small terciario" onClick={() => anadir({})}>Línea sin artículo</button>
          {metodo === "Sustitucion" && !deTicket && <button type="button" className="btn small terciario" onClick={() => onCambio((f) => ({ ...f, suplidosNuevos: [...f.suplidosNuevos, { clave: claveNueva(), concepto: "", justificante: "", importe: "" }] }))}>Suplido</button>}
        </div>
        {metodo === "Sustitucion" && form.suplidosNuevos.map((s, i) => (
          <div key={s.clave} className="rejilla suplido-anadido">
            <Campo etiqueta="Suplido" id={`rf_suplido_${s.clave}`}><input id={`rf_suplido_${s.clave}`} maxLength={200} autoFocus value={s.concepto} onChange={(e) => cambiarSuplido(s.clave, { concepto: e.target.value })} /></Campo>
            <Campo etiqueta="Factura o recibo" id={`rf_justificante_${s.clave}`}><input id={`rf_justificante_${s.clave}`} maxLength={60} value={s.justificante} onChange={(e) => cambiarSuplido(s.clave, { justificante: e.target.value })} /></Campo>
            <Campo etiqueta="Importe" id={`rf_importe_${s.clave}`}>
              <span className="cantidad-unidad">
                <input id={`rf_importe_${s.clave}`} type="number" step="any" min={0} className="num" value={s.importe} onChange={(e) => cambiarSuplido(s.clave, { importe: e.target.value })} />
                <button type="button" className="btn small ghost" aria-label={`Quitar ${s.concepto || `el suplido ${i + 1}`}`} onClick={() => onCambio((f) => ({ ...f, suplidosNuevos: f.suplidosNuevos.filter((y) => y.clave !== s.clave) }))}>Quitar</button>
              </span>
            </Campo>
          </div>
        ))}
        {form.anadidas.length > 0 && (
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-lineas" aria-label="Líneas que se añaden">
              {cabecera("Descripción")}
              <tbody>
                {form.anadidas.map((l, i) => {
                  const nombre = l.descripcion || `la línea ${i + 1}`;
                  const importe = l.resta ? -descuentoPorIva(l, form, propuesta).reduce((t, x) => t + x.importe, 0) : importeEscrito(l);
                  return (
                    <tr key={l.clave}>
                      <td data-titulo="Descripción">
                        <div className="articulo-linea">
                          <input aria-label={`${l.resta ? "Concepto del descuento" : "Descripción de la línea"} ${i + 1}`} maxLength={300} autoFocus={l.clave === ultima && !l.productoId} value={l.descripcion} onChange={(e) => cambiarAnadida(l.clave, { descripcion: e.target.value })} />
                          {l.referencia && <span className="dato-menor mono">{l.referencia}</span>}
                          {l.resta && <span className="dato-menor">Descuento</span>}
                        </div>
                      </td>
                      {varias && (
                        <td data-titulo="De la factura">
                          <select aria-label={`Factura de ${nombre}`} value={l.facturaId} onChange={(e) => cambiarAnadida(l.clave, { facturaId: e.target.value })}>
                            {!l.productoId && <option value="">Todas</option>}
                            {facturas.map((x) => <option key={x.id} value={x.id}>{x.numero}</option>)}
                          </select>
                        </td>
                      )}
                      {l.resta ? (
                        <td data-titulo="Se descuentan" className="num" colSpan={3}>
                          <span className="cantidad-unidad">
                            <input type="number" step="any" min={0} className="num" aria-label={`Cuánto se descuenta por ${nombre}`} value={l.precio} onChange={(e) => cambiarAnadida(l.clave, { precio: e.target.value })} />
                            <select aria-label={`En qué se descuenta ${nombre}`} value={l.enPorcentaje ? "%" : ""} onChange={(e) => cambiarAnadida(l.clave, { enPorcentaje: e.target.value === "%" })}>
                              <option value="">{simbolo}</option>
                              <option value="%">%</option>
                            </select>
                          </span>
                        </td>
                      ) : (
                        <>
                          <td data-titulo="Cantidad" className="num"><input type="number" step="any" min={0} className="num" autoFocus={l.clave === ultima && !!l.productoId} aria-label={`Cantidad de ${nombre}`} value={l.cantidad} onChange={(e) => cambiarAnadida(l.clave, { cantidad: e.target.value })} /></td>
                          <td data-titulo="Precio" className="num"><input type="number" step="any" min={0} className="num precio" aria-label={`Precio de ${nombre}`} value={l.precio} onChange={(e) => cambiarAnadida(l.clave, { precio: e.target.value })} /></td>
                          <td data-titulo="Dto. %" className="num"><input type="number" step="any" min={0} max={100} className="num corto" aria-label={`Descuento de ${nombre}`} value={l.descuento} onChange={(e) => cambiarAnadida(l.clave, { descuento: e.target.value })} /></td>
                        </>
                      )}
                      <td data-titulo="Impuesto"><SelectorIva corto valor={l.codigoIva} opciones={deVenta} vacio={l.resta && (variosIvas || !l.codigoIva) ? "El de cada línea" : undefined} nombre={`Impuesto de ${nombre}`} onCambio={(codigoIva) => cambiarAnadida(l.clave, { codigoIva })} /></td>
                      <td data-titulo={deTicket ? "Importe" : "Base"} className="num">{l.precio.trim() === "" ? "" : dinero(importe)}</td>
                      <td className="acciones-fila"><button type="button" className="btn small ghost" aria-label={`Quitar ${nombre}`} onClick={() => onCambio((f) => ({ ...f, anadidas: f.anadidas.filter((y) => y.clave !== l.clave) }))}>Quitar</button></td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  );
}
