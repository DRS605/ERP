import { useState } from "react";
import type { ClientePagador, PagadorDeVenta } from "../lib/pagadorVenta";
import type { Cliente } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { BuscadorCliente } from "./BuscadorCliente";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";

interface Props {
  cliente: ClientePagador & { codigo?: string | null };
  /** Se puede hacer para otro. Sin él, el documento ya es suyo. */
  onOtroCliente?: () => void;
  pagador: PagadorDeVenta;
  /** Elige quién lo paga; null: el mismo que lo recibe. Sin él, ya no se cambia. */
  onPagador?: (otro: Cliente | null) => Promise<void>;
}

/** De quién es un documento de venta y a quién se factura, si es a otro. */
export function ClienteDocumento({ cliente, onOtroCliente, pagador: { otro }, onPagador }: Props) {
  const [buscando, setBuscando] = useState(false);
  const toast = useToast();
  const elegir = (c: Cliente | null) => {
    setBuscando(false);
    void onPagador?.(c && c.id !== cliente.id ? c : null).catch((e: Error) => toast(e.message, "err"));
  };
  return (
    <>
      <p className="elegido-documento">
        <span>Cliente</span> <strong><Enlace a={`/clientes/${cliente.id}`}>{cliente.nombre}</Enlace></strong> {cliente.codigo && <span className="mono">{cliente.codigo}</span>}
        {onOtroCliente && <button type="button" className="btn small ghost" onClick={onOtroCliente}>Cambiar</button>}
        {onPagador && !otro && !buscando && <button type="button" className="btn small ghost" onClick={() => setBuscando(true)}>Facturar a otro cliente</button>}
      </p>
      {buscando ? (
        <div className="rejilla">
          <Campo etiqueta="Se factura a" id="dv_paga" ancho={4}><BuscadorCliente id="dv_paga" autoFocus onElegir={elegir} /></Campo>
          <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => setBuscando(false)}>Dejarlo como estaba</button></div>
        </div>
      ) : otro && (
        <p className="elegido-documento">
          <span>Se factura a</span> <strong><Enlace a={`/clientes/${otro.id}`}>{otro.nombre}</Enlace></strong>
          {onPagador && <button type="button" className="btn small ghost" aria-label="Cambiar a quién se factura" onClick={() => setBuscando(true)}>Cambiar</button>}
          {onPagador && <button type="button" className="btn small ghost" onClick={() => elegir(null)}>Facturar al que lo recibe</button>}
        </p>
      )}
    </>
  );
}
