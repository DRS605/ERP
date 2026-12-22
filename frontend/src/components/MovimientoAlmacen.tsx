import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sumarLeido, type Almacen, type ArticuloStock } from "../lib/movimientosStock";
import { Campo } from "./Ficha";
import { LectorCodigos } from "./LectorCodigos";
import { Modal } from "./Modal";
import { hoyIso } from "../lib/hoy";

export type TipoMovimiento = "entrada" | "salida" | "ajuste" | "traspaso";
export const MOVIMIENTOS: Record<TipoMovimiento, { titulo: string; hecho: string }> = {
  entrada: { titulo: "Entrada", hecho: "Entrada registrada." },
  salida: { titulo: "Salida", hecho: "Salida registrada." },
  ajuste: { titulo: "Ajuste por recuento", hecho: "Ajuste registrado." },
  traspaso: { titulo: "Traspaso", hecho: "Traspaso registrado." },
};

interface Ubicacion { id: string; almacenId: string; codigo: string; nombre: string | null; activa?: boolean; }

interface Props {
  tipo: TipoMovimiento;
  almacenId: string;
  almacenes: Almacen[];
  articulos: ArticuloStock[];
  onRegistrado: () => void;
  onCerrar: () => void;
}

/** Entrada, salida, ajuste o traspaso de un artículo en un almacén. */
export function MovimientoAlmacen({ tipo, almacenId, almacenes, articulos, onRegistrado, onCerrar }: Props) {
  const otros = almacenes.filter((a) => a.id !== almacenId);
  const [form, setForm] = useState({
    productoId: articulos[0]?.id ?? "", cantidad: "", fecha: hoyIso(), ubicacionId: "", lote: "", caducidad: "", coste: "", motivo: "", referencia: "",
    destinoId: otros[0]?.id ?? "", ubicacionDestinoId: "",
  });
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);
  useEffect(() => {
    api.get<Ubicacion[]>("/inventario/ubicaciones").then((l) => setUbicaciones(Array.isArray(l) ? l : [])).catch(() => setUbicaciones([]));
  }, []);

  const unidad = articulos.find((a) => a.id === form.productoId)?.unidad;
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));
  const traspaso = tipo === "traspaso";

  async function registrar() {
    if (!form.productoId) throw new Error("Elige un artículo.");
    // En un recuento, cero es una respuesta: no queda nada.
    if (!form.cantidad.trim() || (tipo !== "ajuste" && !(Number(form.cantidad) > 0))) throw new Error("Indica una cantidad mayor que cero.");
    const base = { productoId: form.productoId, cantidad: Number(form.cantidad), fecha: form.fecha || null, lote: form.lote.trim() || null };
    await api.post(`/inventario/${tipo}`, traspaso
      ? { ...base, almacenOrigenId: almacenId, almacenDestinoId: form.destinoId, ubicacionOrigenId: form.ubicacionId || null, ubicacionDestinoId: form.ubicacionDestinoId || null }
      : {
          ...base, almacenId, ubicacionId: form.ubicacionId || null, motivo: form.motivo.trim() || null, referencia: form.referencia.trim() || null,
          ...(tipo === "entrada" && { costeUnitario: form.coste.trim() ? Number(form.coste) : null, caducidad: form.caducidad || null }),
        });
    onRegistrado();
  }

  const selectorUbicacion = (id: string, etiqueta: string, almacen: string, campo: "ubicacionId" | "ubicacionDestinoId") => {
    const suyas = ubicaciones.filter((u) => u.almacenId === almacen);
    return suyas.length > 0 && (
      <Campo etiqueta={etiqueta} id={id}>
        <select id={id} value={form[campo]} onChange={poner(campo)}>
          <option value="">Sin ubicación</option>
          {suyas.map((u) => <option key={u.id} value={u.id}>{u.nombre ? `${u.codigo} · ${u.nombre}` : u.codigo}</option>)}
        </select>
      </Campo>
    );
  };

  return (
    <Modal titulo={`${MOVIMIENTOS[tipo].titulo} · ${almacenes.find((a) => a.id === almacenId)?.nombre ?? ""}`} ancho={680} onGuardar={registrar} onCerrar={onCerrar} textoGuardar="Registrar">
      {/* El código de barras elige el artículo y pone la cantidad que lleve (una caja, sus unidades) y su lote. */}
      <LectorCodigos textoBoton="Leer" onLeido={sumarLeido(setForm)} />
      <div className="rejilla">
        <Campo etiqueta="Artículo" id="mv_prod" ancho={4}>
          <select id="mv_prod" value={form.productoId} onChange={poner("productoId")}>
            {articulos.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Fecha" id="mv_fecha"><input id="mv_fecha" type="date" value={form.fecha} onChange={poner("fecha")} /></Campo>
        <Campo etiqueta={`${tipo === "ajuste" ? "Cantidad contada" : "Cantidad"}${unidad ? ` (${unidad})` : ""}`} id="mv_cant">
          <input id="mv_cant" type="number" step="0.001" min="0" value={form.cantidad} onChange={poner("cantidad")} />
        </Campo>
        <Campo etiqueta="Lote" id="mv_lote"><input id="mv_lote" value={form.lote} onChange={poner("lote")} /></Campo>
        {selectorUbicacion("mv_ubi", traspaso ? "Desde la ubicación" : "Ubicación", almacenId, "ubicacionId")}
        {tipo === "entrada" && (
          <>
            <Campo etiqueta="Coste unitario (€)" id="mv_coste"><input id="mv_coste" type="number" step="0.0001" min="0" value={form.coste} onChange={poner("coste")} /></Campo>
            <Campo etiqueta="Caducidad" id="mv_cad"><input id="mv_cad" type="date" value={form.caducidad} disabled={!form.lote.trim()} onChange={poner("caducidad")} /></Campo>
          </>
        )}
        {traspaso ? (
          <>
            <Campo etiqueta="Almacén destino" id="mv_dest">
              <select id="mv_dest" value={form.destinoId} onChange={(e) => setForm((f) => ({ ...f, destinoId: e.target.value, ubicacionDestinoId: "" }))}>
                {otros.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
              </select>
            </Campo>
            {selectorUbicacion("mv_ubides", "A la ubicación", form.destinoId, "ubicacionDestinoId")}
          </>
        ) : (
          <>
            <Campo etiqueta="Motivo" id="mv_motivo" ancho={4}><input id="mv_motivo" maxLength={200} value={form.motivo} onChange={poner("motivo")} /></Campo>
            <Campo etiqueta="Referencia" id="mv_ref"><input id="mv_ref" maxLength={120} value={form.referencia} onChange={poner("referencia")} /></Campo>
          </>
        )}
      </div>
      {tipo === "entrada" && <p className="nota-campo">Sin coste, la entrada se valora al que ya lleva el artículo.</p>}
    </Modal>
  );
}
