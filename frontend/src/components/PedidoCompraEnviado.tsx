import { useState } from "react";
import { api } from "../lib/cliente";
import { VIAS_ENVIO, type Pedido, type ViaEnvio } from "../lib/pedidosCompra";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Anota que el pedido se le ha hecho llegar al proveedor sin el correo del programa. */
export function PedidoCompraEnviado({ pedido, onHecho, onCerrar }: { pedido: Pedido; onHecho: (pedido: Pedido) => void; onCerrar: () => void }) {
  const [via, setVia] = useState<ViaEnvio>("Email");
  const [destinatario, setDestinatario] = useState("");
  return (
    <Modal titulo={`Registrar envío de ${pedido.numeroCompleto}`} textoGuardar="Registrar envío" onCerrar={onCerrar}
      onGuardar={async () => onHecho(await api.post<Pedido>(`/compras/pedidos/${pedido.id}/marcar-enviado`, { via, destinatario: destinatario.trim() || null }))}>
      <div className="rejilla">
        <Campo etiqueta="Vía de envío" id="pe_via" ancho={3}>
          <select id="pe_via" value={via} onChange={(e) => setVia(e.target.value as ViaEnvio)}>{VIAS_ENVIO.map((v) => <option key={v.valor} value={v.valor}>{v.nombre}</option>)}</select>
        </Campo>
        <Campo etiqueta="Destinatario" id="pe_quien" ancho={3}><input id="pe_quien" maxLength={200} value={destinatario} onChange={(e) => setDestinatario(e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}
