import type { ListaAlbaranes } from "../lib/albaranesVenta";
import { api } from "../lib/cliente";
import type { FuenteDevolvible } from "../lib/devolucionesVenta";
import { nombreTipoFactura, type ListaFacturas } from "../lib/facturas";
import { fecha } from "../lib/format";
import type { Cliente } from "../lib/tipos";
import { Buscador } from "./Buscador";

/** Un cliente, un albarán, una factura o un ticket. */
interface Encontrado { id: string; fuente: FuenteDevolvible; clase: string; numero: string; nombre: string; fecha?: string }

async function buscar(texto: string): Promise<Encontrado[]> {
  const q = encodeURIComponent(texto);
  const [clientes, albaranes, facturas] = await Promise.all([
    api.get<{ elementos: Cliente[] }>(`/clientes/buscar?texto=${q}&tamanoPagina=6`).then((p) => p?.elementos ?? []),
    api.get<ListaAlbaranes>(`/albaranes-venta?texto=${q}`).then((l) => l?.albaranes ?? []),
    api.get<ListaFacturas>(`/facturas/lista?texto=${q}`).then((l) => l?.facturas ?? []),
  ]);
  return [
    ...clientes.map((c): Encontrado => ({ id: c.id, fuente: { que: "clienteId", id: c.id }, clase: "Cliente", numero: c.codigo ?? "", nombre: c.nombre })),
    ...albaranes.filter((a) => a.estado !== "Anulado").slice(0, 6).map((a): Encontrado => ({ id: a.id, fuente: { que: "albaranId", id: a.id }, clase: "Albarán", numero: a.numeroCompleto, nombre: a.clienteNombre, fecha: a.fecha })),
    ...facturas.filter((f) => f.situacion !== "Anulada" && f.situacion !== "Rectificada" && f.tipo !== "Rectificativa").slice(0, 6)
      .map((f): Encontrado => ({ id: f.id, fuente: { que: "facturaId", id: f.id }, clase: nombreTipoFactura(f.tipo), numero: f.numeroCompleto, nombre: f.clienteNombre, fecha: f.fechaEmision })),
  ];
}

/** Busca de qué es lo que se devuelve: por el cliente o por el número del albarán, de la factura o del ticket que trae. */
export function BuscarOrigenDevolucion({ id, onElegir }: { id: string; onElegir: (fuente: FuenteDevolvible) => void }) {
  return (
    <Buscador id={id} autoFocus buscar={buscar} onElegir={(e) => onElegir(e.fuente)} etiqueta="Clientes y documentos encontrados" nada="No hay ningún cliente ni documento que coincida."
      fila={(e) => <span className="documento-encontrado"><span className="clase-encontrado">{e.clase}</span><strong className="mono">{e.numero}</strong><span>{e.nombre}</span>{e.fecha && <span className="fecha-encontrado">{fecha(e.fecha)}</span>}</span>} />
  );
}
