import { useEffect, useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import { VIAS_PEDIDO, type FormularioPedido, type ViaPedido } from "../lib/pedidosVenta";
import { CampoAlmacen, CampoCentro, CampoComercial, CampoFormaPago, type MaestrosVenta } from "./CabeceraVenta";
import { CampoDivisa, type ControlDivisa } from "./CampoDivisa";
import { Campo } from "./Ficha";

interface Props {
  form: FormularioPedido;
  poner: (cambio: Partial<FormularioPedido>) => void;
  maestros: MaestrosVenta;
}

/** Las personas de contacto de un tercero: las que suelen hacer sus pedidos. */
export function usePersonas(sujetoId: string | null | undefined): string[] {
  const [leidas, setLeidas] = useState<{ de: string; nombres: string[] } | null>(null);
  useEffect(() => {
    if (!sujetoId) return;
    let vigente = true;
    api.get<{ nombre: string }[]>(`/sujetos/${sujetoId}/contactos`).then((l) => vigente && setLeidas({ de: sujetoId, nombres: (Array.isArray(l) ? l : []).map((c) => c.nombre) })).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [sujetoId]);
  return leidas && leidas.de === sujetoId ? leidas.nombres : [];
}

/** De un pedido: cuándo se hace y para cuándo es, quién lo pide y por dónde, su número en casa del cliente, quién lo vende y cómo se paga. */
export function CamposPedido({ formaPagoCliente, personas, suAlmacen, fechaFija, divisa, serie, ...suyos }: Props & {
  /** Cómo paga el cliente si no se dice otra cosa. */
  formaPagoCliente?: string | null;
  personas: string[];
  /** El almacén con el que se guardó. */
  suAlmacen?: string;
  /** Ya ha salido algo: el día del pedido no cambia. */
  fechaFija?: boolean;
  divisa: ControlDivisa;
  /** Con qué serie se numera uno nuevo, si se puede elegir. */
  serie?: ReactNode;
}) {
  const { form, poner } = suyos;
  return (
    <div className="rejilla">
      <Campo etiqueta="Fecha" id="pv_fecha"><input id="pv_fecha" type="date" value={form.fecha} disabled={fechaFija} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
      <Campo etiqueta="Fecha de entrega" id="pv_entrega"><input id="pv_entrega" type="date" min={form.fecha} value={form.fechaEntrega} onChange={(e) => poner({ fechaEntrega: e.target.value })} /></Campo>
      <Campo etiqueta="Pedido del cliente" id="pv_suyo"><input id="pv_suyo" maxLength={60} value={form.referencia} onChange={(e) => poner({ referencia: e.target.value })} /></Campo>
      <Campo etiqueta="Solicitado por" id="pv_quien">
        <input id="pv_quien" maxLength={120} list="pv_personas" value={form.solicitadoPor} onChange={(e) => poner({ solicitadoPor: e.target.value })} />
        <datalist id="pv_personas">{personas.map((p) => <option key={p} value={p} />)}</datalist>
      </Campo>
      <Campo etiqueta="Vía de recepción" id="pv_via">
        <select id="pv_via" value={form.via} onChange={(e) => poner({ via: e.target.value as ViaPedido | "" })}>
          <option value="">Sin indicar</option>
          {VIAS_PEDIDO.map((v) => <option key={v.valor} value={v.valor}>{v.nombre}</option>)}
        </select>
      </Campo>
      <CampoAlmacen {...suyos} suAlmacen={suAlmacen} />
      <CampoComercial {...suyos} />
      <CampoFormaPago {...suyos} delCliente={formaPagoCliente} />
      <CampoDivisa {...suyos} divisa={divisa} />
      <CampoCentro {...suyos} />
      {serie}
      <div className="campo ancho-2 casilla-campo"><label className="casilla"><input type="checkbox" checked={form.urgente} onChange={(e) => poner({ urgente: e.target.checked })} />Urgente</label></div>
    </div>
  );
}
