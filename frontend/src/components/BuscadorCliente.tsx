import { api } from "../lib/cliente";
import type { Cliente } from "../lib/tipos";
import { Buscador } from "./Buscador";

const buscar = (texto: string) => api.get<{ elementos: Cliente[] }>(`/clientes/buscar?texto=${encodeURIComponent(texto)}&tamanoPagina=12`).then((p) => p?.elementos ?? []);

/** Busca un cliente por nombre, código o NIF y lo elige. */
export function BuscadorCliente(props: { id: string; onElegir: (cliente: Cliente) => void; autoFocus?: boolean }) {
  return <Buscador {...props} buscar={buscar} etiqueta="Clientes encontrados" nada="Ningún cliente coincide." fila={(c) => <><span className="mono">{c.codigo}</span> {c.nombre}</>} />;
}
