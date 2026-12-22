import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sumarLeido, type Almacen, type ArticuloStock } from "../lib/movimientosStock";
import { Campo } from "./Ficha";
import { cuerpoLotes, loteVacio, reglasDe, seriesDe, type FilaLote } from "../lib/lotes";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { EditorLotes } from "./EditorLotes";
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
    productoId: "", cantidad: "", fecha: hoyIso(), ubicacionId: "", lote: "", caducidad: "", coste: "", motivo: "", referencia: "",
    destinoId: otros[0]?.id ?? "", ubicacionDestinoId: "",
  });
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);
  useEffect(() => {
    api.get<Ubicacion[]>("/inventario/ubicaciones").then((l) => setUbicaciones(Array.isArray(l) ? l : [])).catch(() => setUbicaciones([]));
  }, []);

  // Los lotes de una entrada, si el artículo los lleva. En lo demás basta con decir de cuál es (o ninguno: sale el que toca).
  const [lotes, setLotes] = useState<FilaLote[]>(() => [loteVacio()]);
  // El primero mientras no se elija otro: la lista puede llegar con el diálogo ya abierto.
  const productoId = form.productoId || (articulos[0]?.id ?? "");
  const articulo = articulos.find((a) => a.id === productoId);
  const unidad = articulo?.unidad;
  const reglas = reglasDe(articulo);
  const porLotes = tipo === "entrada" && reglas.trazabilidad !== "Ninguna";
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));
  const traspaso = tipo === "traspaso";

  async function registrar() {
    if (!productoId) throw new Error("Elige un artículo.");
    // En un recuento, cero es una respuesta: no queda nada.
    if (!form.cantidad.trim() || (tipo !== "ajuste" && !(Number(form.cantidad) > 0))) throw new Error("Indica una cantidad mayor que cero.");
    const deLotes = porLotes ? cuerpoLotes(lotes, Number(form.cantidad), reglas, articulo?.nombre ?? "") : null;
    const base = { productoId, cantidad: Number(form.cantidad), fecha: form.fecha || null, lote: form.lote.trim() || null };
    await api.post(`/inventario/${tipo}`, traspaso
      ? { ...base, almacenOrigenId: almacenId, almacenDestinoId: form.destinoId, ubicacionOrigenId: form.ubicacionId || null, ubicacionDestinoId: form.ubicacionDestinoId || null }
      : {
          ...base, almacenId, ubicacionId: form.ubicacionId || null, motivo: form.motivo.trim() || null, referencia: form.referencia.trim() || null,
          ...(deLotes && { lote: null, lotes: deLotes }),
          ...(tipo === "entrada" && { costeUnitario: form.coste.trim() ? Number(form.coste) : null, caducidad: porLotes ? null : form.caducidad || null }),
        });
    onRegistrado();
  }

  /** Cada caja leída suma sus unidades a su lote; un número de serie se añade a la lista. */
  function leido(l: ArticuloLeido) {
    const mismo = productoId === l.producto.id;
    sumarLeido(setForm)(l);
    if (tipo !== "entrada") return;
    setLotes((antes) => {
      const filas = mismo ? antes : [loteVacio()];
      const caducidad = l.caducidad ?? l.consumoPreferente ?? "";
      const enSerie = l.producto.seguimiento === "Serie";
      const codigo = enSerie ? l.serie ?? l.lote : l.lote;
      if (!codigo) return filas;
      if (enSerie) return [{ ...filas[0], codigo: [...new Set([...seriesDe(filas[0].codigo), codigo])].join("\n"), caducidad: filas[0].caducidad || caducidad }];
      const suma = (f: FilaLote) => String((Number(f.cantidad.replace(",", ".")) || 0) + l.cantidad).replace(".", ",");
      if (filas.some((f) => f.codigo.trim() === codigo)) return filas.map((f) => (f.codigo.trim() === codigo ? { ...f, cantidad: suma(f) } : f));
      const nuevo = loteVacio({ codigo, cantidad: suma(loteVacio()), caducidad, fabricado: l.produccion ?? "" });
      return [...filas.filter((f) => f.codigo.trim()), nuevo];
    });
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
    <Modal titulo={`${MOVIMIENTOS[tipo].titulo} · ${almacenes.find((a) => a.id === almacenId)?.nombre ?? ""}`} ancho={porLotes ? 760 : 680} onGuardar={registrar} onCerrar={onCerrar} textoGuardar="Registrar">
      {/* El código de barras elige el artículo y pone la cantidad que lleve (una caja, sus unidades) y su lote. */}
      <LectorCodigos textoBoton="Leer" onLeido={leido} />
      <div className="rejilla">
        <Campo etiqueta="Artículo" id="mv_prod" ancho={4}>
          <select id="mv_prod" value={productoId} onChange={(e) => { poner("productoId")(e); setLotes([loteVacio()]); }}>
            {articulos.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Fecha" id="mv_fecha"><input id="mv_fecha" type="date" value={form.fecha} onChange={poner("fecha")} /></Campo>
        <Campo etiqueta={`${tipo === "ajuste" ? "Cantidad contada" : "Cantidad"}${unidad ? ` (${unidad})` : ""}`} id="mv_cant">
          <input id="mv_cant" type="number" step="0.001" min="0" value={form.cantidad} onChange={poner("cantidad")} />
        </Campo>
        {!porLotes && (
          <Campo etiqueta={reglas.trazabilidad === "Serie" ? "Número de serie" : "Lote"} id="mv_lote"><input id="mv_lote" className="mono" maxLength={80} value={form.lote} onChange={poner("lote")} /></Campo>
        )}
        {selectorUbicacion("mv_ubi", traspaso ? "Desde la ubicación" : "Ubicación", almacenId, "ubicacionId")}
        {tipo === "entrada" && (
          <>
            <Campo etiqueta="Coste unitario (€)" id="mv_coste"><input id="mv_coste" type="number" step="0.0001" min="0" value={form.coste} onChange={poner("coste")} /></Campo>
            {!porLotes && <Campo etiqueta="Caducidad" id="mv_cad"><input id="mv_cad" type="date" value={form.caducidad} disabled={!form.lote.trim()} onChange={poner("caducidad")} /></Campo>}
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
      {porLotes && <EditorLotes id="mv" filas={lotes} onCambio={setLotes} reglas={reglas} entra={Number(form.cantidad) || 0} dia={form.fecha || hoyIso()} articulo={articulo?.nombre ?? ""} />}
      {tipo === "entrada" && <p className="nota-campo">Sin coste, la entrada se valora al que ya lleva el artículo.</p>}
    </Modal>
  );
}
