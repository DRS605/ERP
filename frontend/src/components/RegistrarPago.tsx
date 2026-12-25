import { useState } from "react";
import { api } from "../lib/cliente";
import type { PlazoPendiente } from "../lib/cobros";
import { hoyIso } from "../lib/hoy";
import { dineroEn, esEuro } from "../lib/moneda";
import { useToast } from "../lib/toast";
import { CampoCaja, useCajaDeCobro } from "./CampoCaja";
import { Campo } from "./Ficha";
import { useImporteEnBanco } from "./ImporteEnBanco";
import { Modal } from "./Modal";
import { METODOS_COBRO } from "./RegistrarCobro";

interface Props {
  /** La factura de compra. */
  factura: { id: string; titulo: string; proveedor: string; divisa?: string };
  /** El vencimiento que se paga: se propone lo que le falta. */
  plazo: PlazoPendiente;
  /** «Plazo 1 de 3, vence el 31/01/2027». */
  detalle?: string;
  metodo?: string;
  /** Es dinero que devuelve el proveedor de lo que hay a favor, que se da en positivo en `plazo`. */
  reembolso?: boolean;
  onHecho: () => void;
  onCerrar: () => void;
}

/** Apunta un pago de una factura de compra, entero o en parte, o el reembolso de lo que el proveedor debe. Si no va en euros, lo que se paga en su moneda y lo que sale del banco. */
export function RegistrarPago({ factura, plazo, detalle, metodo: suyo = "Transferencia", reembolso, onHecho, onCerrar }: Props) {
  const toast = useToast();
  const euro = esEuro(factura.divisa);
  const { dinero } = dineroEn(factura.divisa);
  const propuesto = euro ? plazo.pendiente : plazo.pendienteDivisa ?? 0;
  const [importe, setImporte] = useState(String(propuesto));
  const [fecha, setFecha] = useState(hoyIso());
  const [metodo, setMetodo] = useState(suyo);
  const [deCaja, setDeCaja] = useState<string | null>(null);
  const { abiertas, caja } = useCajaDeCobro(metodo, deCaja);
  const banco = useImporteEnBanco({ id: "pa_banco", divisa: factura.divisa, importe, fecha, plazos: [plazo], sale: !reembolso });
  async function pagar() {
    const datos = { ...banco.cuerpo(), fecha: fecha || null, metodo, ...(caja && { cajaId: caja }) };
    if (reembolso) await api.post(`/compras/facturas/${factura.id}/reembolso`, datos);
    else await api.post("/pagos", { gastoId: factura.id, ...datos });
    toast(reembolso ? "Reembolso registrado." : "Pago registrado.", "ok");
    onHecho();
  }
  return (
    <Modal titulo={`${reembolso ? "Reembolso" : "Pagar"} · ${factura.titulo}`} onGuardar={pagar} onCerrar={onCerrar} textoGuardar={reembolso ? "Registrar reembolso" : "Registrar pago"}>
      <p>{factura.proveedor}: {reembolso ? "saldo a favor" : "importe pendiente"} <strong>{dinero(propuesto)}</strong>.{detalle && ` ${detalle}.`}</p>
      <div className="rejilla">
        <Campo etiqueta={euro ? "Importe (€)" : `${reembolso ? "Importe reembolsado" : "Importe pagado"} (${factura.divisa})`} id="pa_importe"><input id="pa_importe" type="number" step="0.01" min="0" value={importe} onChange={(e) => setImporte(e.target.value)} /></Campo>
        <Campo etiqueta="Fecha" id="pa_fecha"><input id="pa_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Método" id="pa_metodo">
          <select id="pa_metodo" value={metodo} onChange={(e) => setMetodo(e.target.value)}>{METODOS_COBRO.filter((m) => !reembolso || m.valor !== "Domiciliacion").map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
        <CampoCaja id="pa_caja" etiqueta={reembolso ? "Entrada en caja" : "Salida de caja"} abiertas={abiertas} caja={caja} onCambio={setDeCaja} />
        {banco.campo}
      </div>
    </Modal>
  );
}
