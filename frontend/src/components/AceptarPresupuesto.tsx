import { useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import type { PedidoVenta } from "../lib/pedidosVenta";
import type { Presupuesto } from "../lib/presupuestos";
import type { FacturaHecha } from "./FacturarAlbaranes";
import type { useControlRiesgo } from "./ControlRiesgo";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

type Destino = "pedido" | "parte" | "albaran" | "factura";
/** Lo que dice el botón: qué viene después. */
const HACER: Record<Destino, string> = { pedido: "Hacer el pedido", parte: "Elegir qué se pide", albaran: "Preparar el albarán", factura: "Emitir la factura" };

interface Props {
  presupuesto: Presupuesto;
  riesgo: ReturnType<typeof useControlRiesgo>;
  onPedido: (pedido: PedidoVenta) => void;
  /** Solo quiere una parte: se elige en un pedido nuevo, que se abre con lo que lleva el presupuesto. */
  onParte: () => void;
  onFactura: (factura: FacturaHecha) => void;
  /** Se entrega con un albarán, que se abre con lo que lleva el presupuesto. */
  onAlbaran: () => void;
  onCerrar: () => void;
}

/** El cliente dice que sí: se elige en qué se convierte lo que se le ofreció. */
export function AceptarPresupuesto({ presupuesto: p, riesgo, onPedido, onParte, onFactura, onAlbaran, onCerrar }: Props) {
  const [destino, setDestino] = useState<Destino>("pedido");
  const [entrega, setEntrega] = useState("");
  const [referencia, setReferencia] = useState(p.cabecera?.referencia ?? "");
  const [confirmar, setConfirmar] = useState(true);
  const opciones: { valor: Destino; nombre: string; detalle: string }[] = [
    { valor: "pedido", nombre: "Hacer un pedido con todo", detalle: "Se entrega y se factura después." },
    { valor: "parte", nombre: "Hacer un pedido con una parte", detalle: "Se elige qué y cuánto: lo demás se podrá pedir en otro." },
    { valor: "albaran", nombre: "Entregarlo ya con un albarán", detalle: "Todo o una parte: lo demás se podrá entregar en otro." },
    { valor: "factura", nombre: "Facturarlo ya", detalle: `Se emite la factura de ${dineroEn(p.divisa).dinero(p.total)} y la mercancía sale con ella.` },
  ];

  async function aceptar() {
    if (destino === "albaran") return onAlbaran();
    if (destino === "parte") return onParte();
    if (destino === "factura") {
      await riesgo.ejecutar((cabeceras) => api.post<FacturaHecha>(`/presupuestos/${p.id}/aceptar`, {}, cabeceras), onFactura);
    } else {
      await riesgo.ejecutar((cabeceras) => api.post<PedidoVenta>("/pedidos-venta/desde-presupuesto",
        { presupuestoId: p.id, fechaEntrega: entrega || null, referencia: referencia.trim(), confirmar }, cabeceras), onPedido);
    }
  }

  return (
    <Modal titulo={`Aceptar ${p.numeroCompleto}`} textoGuardar={HACER[destino]} onCerrar={onCerrar} onGuardar={aceptar}>
      {p.situacion === "Caducado" && <p className="aviso error" role="alert">Valía hasta el {fecha(p.validez)}: comprueba que los precios se mantienen.</p>}
      <div className="elegir-destino" role="radiogroup" aria-label="Qué se hace con lo aceptado">
        {opciones.map((o) => (
          <label key={o.valor} className="casilla">
            <input type="radio" name="ap_destino" checked={destino === o.valor} onChange={() => setDestino(o.valor)} />
            <span>{o.nombre}<span className="dato-menor">{o.detalle}</span></span>
          </label>
        ))}
      </div>
      {destino === "pedido" && (
        <div className="rejilla">
          <Campo etiqueta="Fecha de entrega" id="ap_entrega" ancho={3}><input id="ap_entrega" type="date" value={entrega} onChange={(e) => setEntrega(e.target.value)} /></Campo>
          <Campo etiqueta="Su número de pedido" id="ap_suyo" ancho={3}><input id="ap_suyo" maxLength={60} value={referencia} onChange={(e) => setReferencia(e.target.value)} /></Campo>
          <div className="campo ancho-6"><label className="casilla"><input type="checkbox" checked={confirmar} onChange={(e) => setConfirmar(e.target.checked)} />Dejarlo confirmado</label></div>
        </div>
      )}
    </Modal>
  );
}
