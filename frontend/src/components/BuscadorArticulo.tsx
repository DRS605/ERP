import { useCallback } from "react";
import { api } from "../lib/cliente";
import type { Articulo, PaginaArticulos } from "../lib/articulos";
import { Buscador } from "./Buscador";

interface Props {
  id: string;
  onElegir: (articulo: Articulo) => void;
  /** Solo los que se venden o los que se compran. */
  uso?: "Venta" | "Compra";
  /** Busca también por el código y el nombre que este cliente da a los artículos. */
  clienteId?: string;
  autoFocus?: boolean;
}

/** Busca un artículo por nombre, código, alias o código de barras y lo elige. */
export function BuscadorArticulo({ uso, clienteId, ...resto }: Props) {
  const buscar = useCallback(
    (texto: string) => api.get<PaginaArticulos>(`/productos/buscar?texto=${encodeURIComponent(texto)}${uso ? `&uso=${uso}` : ""}${clienteId ? `&clienteId=${clienteId}` : ""}&tamanoPagina=12`).then((p) => p?.elementos ?? []),
    [uso, clienteId],
  );
  return <Buscador {...resto} buscar={buscar} etiqueta="Artículos encontrados" nada="Ningún artículo coincide." fila={(a) => <><span className="mono">{a.referencia}</span> {a.nombre}{a.delCliente && <span className="dato-menor">Su ref. {a.delCliente.codigo}{a.delCliente.nombre && ` · ${a.delCliente.nombre}`}</span>}</>} />;
}
