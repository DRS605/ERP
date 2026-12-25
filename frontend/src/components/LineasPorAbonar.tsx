import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { lineaDeGuardada, type FacturaCompra, type FacturaCompraAbierta, type LineaFacturaCompra, type LineaFacturaForm } from "../lib/facturasCompra";
import { cantidad, fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { DECIMALES_PRECIO, precioTexto } from "../lib/pedidosCompra";
import { causaDeCompra, lineaQueRectifica, precioNeto, type QueSeAbona, type RectificacionEscrita } from "../lib/rectificativasCompra";
import { redondear } from "../lib/redondeo";
import { cantidadCon } from "../lib/unidades";
import { Campo } from "./Ficha";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

/** Una línea de una factura rectificada, con lo que ya le han abonado otras rectificativas y esta. */
interface PorAbonar { l: LineaFacturaCompra; /** Lo que queda de ella y a qué precio. */ queda: number; precio: number; puesta: boolean }
interface Rectificada { factura: FacturaCompra; numero: string; lineas: PorAbonar[] }

const suma = (importes: number[], decimales = 6) => redondear(importes.reduce((t, x) => t + x, 0), decimales);

function lineaPorAbonar(l: LineaFacturaCompra, otras: LineaFacturaCompra[], puestas: LineaFacturaForm[]): PorAbonar {
  const suyas = otras.filter((x) => x.rectifica?.lineaId === l.id);
  const escritas = puestas.filter((x) => x.rectifica?.lineaId === l.id).map((x) => Number(x.cantidad) || 0);
  const abonada = -suma([...suyas.map((x) => x.cantidad), ...escritas].filter((x) => x < 0));
  // Lo que ya se ha abonado de su precio, sin cambiar la cantidad.
  const deSuPrecio = suma(suyas.filter((x) => x.cantidad > 0 && x.importe < 0).map((x) => x.importe));
  return { l, queda: Math.max(0, suma([l.cantidad, -abonada], 4)), precio: redondear(precioNeto(l) + (l.cantidad ? deSuPrecio / l.cantidad : 0), 6), puesta: puestas.some((x) => x.rectifica?.lineaId === l.id) };
}

interface Props {
  rectifica: RectificacionEscrita;
  /** Las que ya están en la rectificativa. */
  puestas: LineaFacturaForm[];
  /** La que se corrige, si ya está registrada. */
  rectificativaId?: string;
  onAnadir: (lineas: LineaFacturaForm[]) => void;
  onCerrar: () => void;
}

/** Las líneas de las facturas rectificadas: cuáles corrige y en cuánto. Por sustitución se copian enteras para dejarlas como han de quedar. */
export function LineasPorAbonar({ rectifica: r, puestas, rectificativaId, onAnadir, onCerrar }: Props) {
  const entera = r.metodo === "Sustitucion";
  const [facturas, setFacturas] = useState<Rectificada[] | null>(null);
  const [error, setError] = useState("");
  const [abona, setAbona] = useState<QueSeAbona>(causaDeCompra(r.causa)?.abona ?? "cantidad");
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [escritas, setEscritas] = useState<Record<string, string>>({});
  const [descuento, setDescuento] = useState("");
  const ids = r.facturas.flatMap((f) => f.facturaId ?? []).join(",");
  useEffect(() => {
    let vigente = true;
    async function leer(id: string): Promise<Rectificada> {
      const a = await api.get<FacturaCompraAbierta>(`/compras/facturas/${id}`);
      const otras = await Promise.all((a.rectificativas ?? []).filter((x) => x.estado !== "Anulado" && x.id !== rectificativaId).map((x) => api.get<FacturaCompraAbierta>(`/compras/facturas/${x.id}`)));
      return {
        factura: a.factura, numero: a.factura.numeroFacturaProveedor ?? a.factura.numeroCompleto ?? "",
        lineas: a.factura.lineas.map((l) => lineaPorAbonar(l, otras.flatMap((x) => x.factura.lineas), puestas)),
      };
    }
    Promise.all(ids.split(",").filter(Boolean).map(leer)).then((l) => { if (vigente) { setFacturas(l); if (entera) setElegidas(new Set(l.flatMap((f) => f.lineas.filter((x) => !x.puesta).map((x) => x.l.id)))); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ids]);

  const disponible = (x: PorAbonar) => (entera ? !x.puesta : abona === "precio" || x.queda > 0);
  const conDescuento = (precio: number) => redondear(precio * (1 - (Number(descuento.replace(",", ".")) || 0) / 100), 6);
  const propuesto = (x: PorAbonar) => (abona === "cantidad" ? String(x.queda) : precioTexto(conDescuento(x.precio)));
  const valor = (x: PorAbonar) => escritas[x.l.id] ?? propuesto(x);
  const importe = (x: PorAbonar) => redondear(abona === "cantidad" ? -(Number(valor(x)) || 0) * x.precio : (Number(valor(x)) - x.precio) * x.l.cantidad);
  const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));

  function anadir() {
    const nuevas = (facturas ?? []).flatMap(({ factura, numero, lineas }) => lineas.filter((x) => elegidas.has(x.l.id) && disponible(x)).flatMap((x) => {
      const [de, suya] = [{ facturaId: factura.id, numero }, lineaDeGuardada(x.l)];
      if (entera) return [lineaQueRectifica(suya, x.l, de, null)];
      if (abona === "precio") {
        // Lo que ya se abonó antes de su precio también cuenta.
        const baja = redondear(Number(valor(x)) - x.precio, 6);
        if (!baja) throw new Error(`Indica el precio correcto de «${x.l.descripcion}».`);
        return [lineaQueRectifica(suya, x.l, de, { precio: redondear(precioNeto(x.l) + baja, 6) })];
      }
      const cuanto = Number(valor(x));
      if (!(cuanto > 0)) throw new Error(`Indica la cantidad de «${x.l.descripcion}».`);
      if (cuanto > x.queda) throw new Error(`De «${x.l.descripcion}» quedan ${cantidad(x.queda)} por abonar.`);
      const abono = lineaQueRectifica(suya, x.l, de, { cantidad: cuanto });
      // Con otro impuesto se abona la línea y se factura otra vez con el que corresponde.
      return r.causa === "ErrorIva" ? [abono, { ...lineaQueRectifica(suya, x.l, de, null), cantidad: String(cuanto), importe: cuanto === x.l.cantidad ? suya.importe : null }] : [abono];
    }));
    if (nuevas.length === 0) throw new Error("Selecciona las líneas rectificadas.");
    onAnadir(nuevas);
  }

  return (
    <Modal titulo="Líneas de las facturas rectificadas" ancho={940} textoGuardar="Añadir a la rectificativa" onCerrar={onCerrar} onGuardar={facturas?.length ? async () => anadir() : undefined}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!facturas && !error && <p>Cargando…</p>}
      {facturas && !entera && (
        <div className="rejilla">
          <div className="campo ancho-3 casilla-campo">
            <div className="segmentado" role="group" aria-label="Rectificar">
              {([["cantidad", "Cantidad"], ["precio", "Precio"]] as const).map(([v, nombre]) => <button key={v} type="button" className={abona === v ? "activo" : ""} aria-pressed={abona === v} onClick={() => { setAbona(v); setEscritas({}); }}>{nombre}</button>)}
            </div>
          </div>
          {abona === "precio" && <Campo etiqueta="Descuento, %" id="la_dto" ancho={1}><input id="la_dto" className="num" inputMode="decimal" value={descuento} onChange={(e) => { setDescuento(e.target.value); setEscritas({}); }} /></Campo>}
        </div>
      )}
      {facturas?.map(({ factura: f, numero, lineas }) => {
        const { dinero, unitario } = dineroEn(f.divisa);
        const claves = lineas.filter(disponible).map((x) => x.l.id);
        return (
          <section key={f.id} className="documento-recuperable">
            <h3>
              {claves.length > 0 && <MarcaFilas claves={claves} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar todas las líneas de la factura ${numero}`} />}
              <span>Factura <span className="mono">{numero}</span></span>
              <span className="dato">{fecha(f.fechaFactura ?? f.fecha)}</span>
              <span className="dato">{dinero(f.totalDocumento ?? f.totalDivisa ?? f.total)}</span>
            </h3>
            <table className="tabla-ficha tabla-lineas" aria-label={`Líneas de la factura ${numero}`}>
              <thead><tr><th aria-label="Seleccionar" /><th>Artículo o concepto</th><th className="num">Facturado</th><th className="num">Precio</th>{entera ? <th className="num">Base</th> : <><th className="num">{abona === "cantidad" ? "Cantidad abonada" : "Precio correcto"}</th><th className="num">Abono</th></>}</tr></thead>
              <tbody>
                {lineas.map((x) => {
                  const { l } = x;
                  const libre = disponible(x);
                  return (
                    <tr key={l.id}>
                      <td>{libre && <MarcaFilas claves={[l.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${l.descripcion}`} />}</td>
                      <td data-titulo="Artículo o concepto"><div>{l.descripcion}{l.origen?.documento && <span className="dato-menor mono">{l.origen.documento}</span>}</div></td>
                      <td data-titulo="Facturado" className="num"><div>{cantidadCon(l.cantidad, l.unidad)}{!entera && x.queda !== l.cantidad && <span className="dato-menor">Pendiente de abonar {cantidad(x.queda)}</span>}</div></td>
                      <td data-titulo="Precio" className="num">{unitario(x.precio, DECIMALES_PRECIO)}</td>
                      {entera ? <td data-titulo="Base" className="num">{dinero(l.importe)}</td> : (
                        <>
                          <td data-titulo={abona === "cantidad" ? "Cantidad abonada" : "Precio correcto"} className="num">
                            {libre && (
                              <input type="number" step="any" min={0} className="num" aria-label={`${abona === "cantidad" ? "Cantidad abonada" : "Precio correcto"} de ${l.descripcion}`} value={valor(x)}
                                onChange={(e) => { setEscritas((antes) => ({ ...antes, [l.id]: e.target.value })); marcar([l.id], abona === "cantidad" ? Number(e.target.value) > 0 : e.target.value.trim() !== ""); }} />
                            )}
                          </td>
                          <td data-titulo="Abono" className="num">{elegidas.has(l.id) && libre ? dinero(importe(x)) : ""}</td>
                        </>
                      )}
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </section>
        );
      })}
    </Modal>
  );
}
