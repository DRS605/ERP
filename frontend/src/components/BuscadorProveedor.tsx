import { api } from "../lib/cliente";
import type { Proveedor } from "../lib/tipos";
import { Buscador } from "./Buscador";

const buscar = (texto: string) => api.get<{ elementos: Proveedor[] }>(`/proveedores/buscar?texto=${encodeURIComponent(texto)}&tamanoPagina=12`).then((p) => p?.elementos ?? []);

/** Busca un proveedor por nombre, código o NIF y lo elige. */
export function BuscadorProveedor(props: { id: string; onElegir: (proveedor: Proveedor) => void; autoFocus?: boolean }) {
  return <Buscador {...props} buscar={buscar} etiqueta="Proveedores encontrados" nada="Sin resultados." fila={(p) => <><span className="mono">{p.codigo}</span> {p.nombre}</>} />;
}
