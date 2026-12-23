import { useEffect, useState } from "react";
import type { Articulo } from "../lib/articulos";
import { api } from "../lib/cliente";
import { nombreUbicacion, ubicacionesDeEntrada, type Ubicacion } from "../lib/movimientosStock";
import type { Recuento } from "../lib/recuentos";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Lo que ya se sabe, de una lectura. */
export interface Aparecido { articulo?: Pick<Articulo, "id" | "nombre" | "unidad" | "seguimiento">; cantidad?: number; lote?: string | null; caducidad?: string | null; ubicacion?: string }

interface Props {
  recuento: Pick<Recuento, "id" | "almacenId">;
  desde: Aparecido;
  onAnadido: (r: Recuento) => void;
  onCerrar: () => void;
}

/** Algo que aparece al contar y no estaba en la hoja. */
export function AnadirARecuento({ recuento, desde, onAnadido, onCerrar }: Props) {
  const [articulo, setArticulo] = useState(desde.articulo ?? null);
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);
  const [form, setForm] = useState({ ubicacionId: "", lote: desde.lote ?? "", caducidad: desde.caducidad ?? "", cantidad: desde.cantidad ? String(desde.cantidad) : "", observaciones: "" });
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));
  const [serie, lotes] = [articulo?.seguimiento === "Serie", articulo?.seguimiento === "Lote" || articulo?.seguimiento === "Serie"];

  useEffect(() => {
    let vigente = true;
    api.get<Ubicacion[]>(`/inventario/ubicaciones?almacenId=${recuento.almacenId}`).then((l) => {
      if (!vigente || !Array.isArray(l)) return;
      setUbicaciones(l);
      const suya = l.find((u) => u.codigo === desde.ubicacion)?.id;
      if (suya) setForm((f) => (f.ubicacionId ? f : { ...f, ubicacionId: suya }));
    }).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [recuento.almacenId, desde.ubicacion]);

  async function anadir() {
    if (!articulo) throw new Error("Elige un artículo.");
    if (lotes && !form.lote.trim()) throw new Error(serie ? "Escribe el número de serie." : "Escribe el lote.");
    if (!(Number(form.cantidad) > 0)) throw new Error("Di cuánto hay.");
    onAnadido(await api.post<Recuento>(`/inventario/recuentos/${recuento.id}/lineas`, {
      productoId: articulo.id, cantidad: Number(form.cantidad), ubicacionId: form.ubicacionId || null, lote: (lotes && form.lote.trim()) || null, caducidad: (lotes && !serie && form.caducidad) || null,
      observaciones: form.observaciones.trim() || null,
    }));
  }

  return (
    <Modal titulo="Añadir algo que ha aparecido" ancho={640} textoGuardar="Añadir" onGuardar={anadir} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Artículo" id="ar_articulo" ancho={6}>
          {articulo
            ? <div className="elegido"><strong>{articulo.nombre}</strong><button type="button" className="enlace" onClick={() => setArticulo(null)}>Cambiar</button></div>
            : <BuscadorArticulo id="ar_articulo" autoFocus onElegir={(a) => setArticulo(a)} />}
        </Campo>
        <Campo etiqueta="Ubicación" id="ar_ubicacion">
          <select id="ar_ubicacion" value={form.ubicacionId} onChange={poner("ubicacionId")}>
            <option value="">Sin ubicación</option>
            {ubicacionesDeEntrada(ubicaciones).map((u) => <option key={u.id} value={u.id}>{nombreUbicacion(u)}</option>)}
          </select>
        </Campo>
        {lotes && <Campo etiqueta={serie ? "Número de serie" : "Lote"} id="ar_lote"><input id="ar_lote" className="mono" maxLength={60} value={form.lote} onChange={poner("lote")} /></Campo>}
        {lotes && !serie && <Campo etiqueta="Caducidad" id="ar_caducidad"><input id="ar_caducidad" type="date" value={form.caducidad} onChange={poner("caducidad")} /></Campo>}
        <Campo etiqueta={`Cantidad${articulo?.unidad ? ` (${articulo.unidad})` : ""}`} id="ar_cantidad"><input id="ar_cantidad" type="number" min="0" step="0.001" value={form.cantidad} onChange={poner("cantidad")} /></Campo>
        <Campo etiqueta="Observaciones" id="ar_obs" ancho={6}><input id="ar_obs" maxLength={200} value={form.observaciones} onChange={poner("observaciones")} /></Campo>
      </div>
    </Modal>
  );
}
