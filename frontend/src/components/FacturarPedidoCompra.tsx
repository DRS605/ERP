import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { etiquetaImpuesto, impuestosDeCompra, useImpuestos } from "../lib/impuestos";
import { conRecepciones, type Pedido } from "../lib/pedidosCompra";
import { redondear } from "../lib/redondeo";
import { ivasDeCompra, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Proveedor } from "../lib/tipos";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { SelectorIva } from "./SelectorIva";

/** Lo que se registraría al facturar ahora el pedido (GET /compras/pedidos/{id}/propuesta-factura), en euros. */
interface PropuestaFactura {
  porcentajeIrpf: number; base: number; cuota: number;
  impuestos: { codigoIva: string; nombre: string; porcentaje: number; base: number; cuota: number }[];
  /** Los conceptos adicionales que faltan por facturar. Los de importe fijo pueden venir en otra factura; los demás van con su mercancía. */
  conceptos?: { id: string; concepto: string; importe: number; fijo: boolean; incluido: boolean }[];
}

/** Registra la factura del proveedor por lo recibido y aún sin facturar o, sin recepciones, por el pedido entero. Antes se cotejan su base y su cuota de cada tipo. */
export function FacturarPedidoCompra({ pedido, onHecho, onCerrar }: { pedido: Pedido; onHecho: (pedido: Pedido, gastos: number) => void; onCerrar: () => void }) {
  const [form, setForm] = useState({ numeroFacturaProveedor: "", fechaFactura: hoyIso(), codigoIva: "", porcentajeIrpf: "0" });
  const [propuesta, setPropuesta] = useState<PropuestaFactura | null>(null);
  /** Los conceptos adicionales que no trae esta factura. */
  const [fuera, setFuera] = useState<string[]>([]);
  const [error, setError] = useState("");
  const { impuestos } = useImpuestos();
  const tipos = useTiposIvaEmpresa(true);
  const opciones = useMemo(() => {
    const catalogo = ivasDeCompra(tipos);
    return catalogo.length ? catalogo : impuestosDeCompra(impuestos);
  }, [tipos, impuestos]);
  const poner = (cambio: Partial<typeof form>) => setForm((f) => ({ ...f, ...cambio }));
  useEffect(() => {
    if (!pedido.proveedorId) return;
    let vigente = true;
    api.get<Proveedor>(`/proveedores/${pedido.proveedorId}`).then((p) => vigente && p?.porcentajeIrpfDefecto && setForm((f) => ({ ...f, porcentajeIrpf: String(p.porcentajeIrpfDefecto) }))).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [pedido.proveedorId]);
  const consulta = new URLSearchParams([...(form.codigoIva ? [["codigoIva", form.codigoIva]] : []), ...fuera.map((id) => ["sinConceptos", id])]).toString();
  useEffect(() => {
    let vigente = true;
    setError("");
    api.get<PropuestaFactura>(`/compras/pedidos/${pedido.id}/propuesta-factura${consulta && `?${consulta}`}`)
      .then((p) => vigente && setPropuesta(p))
      .catch((e: Error) => {
        if (!vigente) return;
        setPropuesta(null);
        setError(e.message);
      });
    return () => {
      vigente = false;
    };
  }, [pedido.id, consulta]);
  // Cada tipo de IVA es un gasto y redondea su retención, como al registrar.
  const retencion = redondear((propuesta?.impuestos ?? []).reduce((t, i) => t + redondear((i.base * (Number(form.porcentajeIrpf) || 0)) / 100, 2), 0), 2);
  const gastos = propuesta?.impuestos.length ?? 1;

  async function facturar() {
    onHecho(await api.post<Pedido>(`/compras/pedidos/${pedido.id}/facturar`, {
      codigoIva: form.codigoIva || null, porcentajeIrpf: Number(form.porcentajeIrpf) || 0, numeroFacturaProveedor: form.numeroFacturaProveedor.trim() || null, fechaFactura: form.fechaFactura || null, sinConceptos: fuera,
    }), gastos);
  }
  return (
    <Modal titulo={`Facturar ${conRecepciones(pedido) ? "recepciones" : "pedido completo"} · ${pedido.numeroCompleto}`} ancho={620} onGuardar={facturar} onCerrar={onCerrar} textoGuardar="Registrar factura">
      <div className="rejilla">
        <Campo etiqueta="Nº factura del proveedor" id="fac_num" ancho={3}><input id="fac_num" maxLength={60} value={form.numeroFacturaProveedor} onChange={(e) => poner({ numeroFacturaProveedor: e.target.value })} /></Campo>
        <Campo etiqueta="Fecha de la factura" id="fac_fecha" ancho={3}><input id="fac_fecha" type="date" value={form.fechaFactura} onChange={(e) => poner({ fechaFactura: e.target.value })} /></Campo>
        <Campo etiqueta="IVA" id="fac_iva" ancho={3}><SelectorIva id="fac_iva" valor={form.codigoIva} opciones={opciones} vacio="Según pedido" onCambio={(codigoIva) => poner({ codigoIva })} /></Campo>
        <Campo etiqueta="IRPF, %" id="fac_irpf" ancho={3}><input id="fac_irpf" type="number" min="0" max="100" step="any" value={form.porcentajeIrpf} onChange={(e) => poner({ porcentajeIrpf: e.target.value })} /></Campo>
      </div>
      {!!propuesta?.conceptos?.length && (
        <fieldset className="grupo-casillas conceptos-factura">
          <legend>Conceptos adicionales</legend>
          {propuesta.conceptos.map((c) => (
            <label key={c.id} className="casilla">
              <input type="checkbox" checked={!fuera.includes(c.id)} disabled={!c.fijo} onChange={(e) => setFuera((antes) => (e.target.checked ? antes.filter((x) => x !== c.id) : [...antes, c.id]))} />
              {c.concepto} · {eur(c.importe)}
            </label>
          ))}
        </fieldset>
      )}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {propuesta && (
        <table className="tabla-ficha" aria-label="Impuestos de la factura">
          <thead><tr><th>Impuesto</th><th className="num">Base</th><th className="num">Cuota</th></tr></thead>
          <tbody>
            {propuesta.impuestos.map((i) => <tr key={i.codigoIva}><td data-titulo="Impuesto">{etiquetaImpuesto(i)}</td><td data-titulo="Base" className="num">{eur(i.base)}</td><td data-titulo="Cuota" className="num">{eur(i.cuota)}</td></tr>)}
            {retencion > 0 && <tr><td colSpan={2}>Retención IRPF ({form.porcentajeIrpf}%)</td><td className="num">−{eur(retencion)}</td></tr>}
            <tr><td colSpan={2}><strong>Total de la factura</strong></td><td className="num"><strong>{eur(redondear(propuesta.base + propuesta.cuota - retencion, 2))}</strong></td></tr>
          </tbody>
        </table>
      )}
      {gastos > 1 && <p className="aviso" role="note">La factura genera {gastos} gastos, uno por tipo de IVA.</p>}
    </Modal>
  );
}
