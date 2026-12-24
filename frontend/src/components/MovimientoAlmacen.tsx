import { useEffect, useState } from "react";
import { almacenDePartida, almacenesDeEntrada, almacenesDeTraspaso, textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import {
  claveHueco, describirHueco, nombreUbicacion, sumarLeido, ubicacionesDeEntrada,
  type Almacen, type ArticuloStock, type DisponibilidadArticulo, type Ubicacion,
} from "../lib/movimientosStock";
import { habitualEn, leerUbicaciones, type UbicacionesDefecto } from "../lib/ubicacionesDefecto";
import { Campo } from "./Ficha";
import { cuerpoLotes, loteVacio, reglasDe, seriesDe, type FilaLote } from "../lib/lotes";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { EditorLotes } from "./EditorLotes";
import { LectorCodigos } from "./LectorCodigos";
import { Modal } from "./Modal";
import { hoyIso } from "../lib/hoy";
import { cantidadCon } from "../lib/unidades";

export type TipoMovimiento = "entrada" | "salida" | "ajuste" | "traspaso";
export const MOVIMIENTOS: Record<TipoMovimiento, { titulo: string; hecho: string }> = {
  entrada: { titulo: "Entrada", hecho: "Entrada registrada." },
  salida: { titulo: "Salida", hecho: "Salida registrada." },
  ajuste: { titulo: "Ajuste por recuento", hecho: "Ajuste registrado." },
  traspaso: { titulo: "Traspaso", hecho: "Traspaso registrado." },
};

interface Props {
  tipo: TipoMovimiento;
  /** Almacén con el que se abre; se puede cambiar. */
  almacenId: string;
  almacenes: Almacen[];
  articulos: ArticuloStock[];
  /** El movimiento es de ese artículo (desde su ficha): no se elige otro. */
  fijo?: ArticuloStock;
  onRegistrado: () => void;
  onCerrar: () => void;
}

/** Contar algo que no está en la lista: otra ubicación u otro lote. */
const OTRO = "otro";

/** Entrada, salida, ajuste o traspaso de un artículo en un almacén. */
export function MovimientoAlmacen({ tipo, almacenId: inicial, almacenes: todos, articulos, fijo, onRegistrado, onCerrar }: Props) {
  // En uno bloqueado no se puede entrar nada, pero sí sacar y contar lo que tiene.
  const almacenes = tipo === "entrada" ? almacenesDeEntrada(todos) : todos;
  const [form, setForm] = useState({
    productoId: fijo?.id ?? "", almacenId: almacenes.some((a) => a.id === inicial) ? inicial : almacenDePartida(almacenes), cantidad: "", fecha: hoyIso(), ubicacionId: "", lote: "", caducidad: "", coste: "", motivo: "", referencia: "",
    destinoId: "", ubicacionDestinoId: "",
  });
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);
  useEffect(() => {
    api.get<Ubicacion[]>("/inventario/ubicaciones").then((l) => setUbicaciones(Array.isArray(l) ? l : [])).catch(() => setUbicaciones([]));
  }, []);

  // Los lotes de una entrada, si el artículo los lleva.
  const [lotes, setLotes] = useState<FilaLote[]>(() => [loteVacio()]);
  // El primero mientras no se elija otro: la lista puede llegar con el diálogo ya abierto.
  const productoId = form.productoId || (articulos[0]?.id ?? "");
  const articulo = fijo ?? articulos.find((a) => a.id === productoId);
  const unidad = articulo?.unidad;
  const reglas = reglasDe(articulo);
  const porLotes = tipo === "entrada" && reglas.trazabilidad !== "Ninguna";
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));
  const [entrada, ajuste, traspaso] = [tipo === "entrada", tipo === "ajuste", tipo === "traspaso"];

  // Lo que hay (para lo que sale o se cuenta) y dónde se guarda si no se dice (para lo que entra).
  const [hay, setHay] = useState<DisponibilidadArticulo | null>(null);
  const [habituales, setHabituales] = useState<UbicacionesDefecto | null>(null);
  useEffect(() => {
    setHay(null);
    setHabituales(null);
    if (!productoId) return;
    let vigente = true;
    if (!entrada) {
      api.get<DisponibilidadArticulo>(`/inventario/disponibilidad/${productoId}`).then((d) => vigente && setHay(d)).catch(() => undefined);
    }
    if (entrada || traspaso) leerUbicaciones("productos", productoId).then((u) => vigente && setHabituales(u)).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [productoId, entrada, traspaso]);

  const enAlmacen = Array.isArray(hay?.porAlmacen) ? hay.porAlmacen.find((a) => a.almacenId === form.almacenId) : undefined;
  const huecos = (enAlmacen?.huecos ?? []).filter((h) => h.cantidad > 0 || ajuste);
  // De dónde sale: "" = lo que toque según el artículo. Un recuento es siempre de un sitio concreto.
  const [elegido, setElegido] = useState<string | null>(null);
  const leidoEn = form.lote ? huecos.find((h) => h.lote === form.lote) : huecos[0];
  // Lo caducado y lo retenido (bloqueado, en cuarentena) solo sale si se elige.
  const servibles = huecos.filter((h) => h.estado !== "Caducado" && !h.retenido && (!form.lote || h.lote === form.lote));
  const origen = elegido ?? (!ajuste && (servibles.length > 0 || !leidoEn) ? "" : leidoEn ? claveHueco(leidoEn) : OTRO);
  const hueco = huecos.find((h) => claveHueco(h) === origen);
  const enOrigen = hueco ? hueco.cantidad : servibles.reduce((t, h) => t + h.cantidad, 0);
  const primero = reglas.trazabilidad === "Ninguna" ? "" : articulo?.salidaLotes === "Antiguedad" ? ", por fecha de entrada" : ", por caducidad más próxima";
  const automatico = form.lote ? `Lote ${form.lote}, ubicación automática` : `Automático${primero}`;

  const conUbicaciones = (almacen: string) => ubicaciones.some((u) => u.almacenId === almacen);
  // Con ubicaciones, también se mueve dentro del mismo almacén.
  const destinos = almacenesDeTraspaso(almacenes).filter((a) => a.id !== form.almacenId || conUbicaciones(a.id));
  const destinoId = destinos.some((a) => a.id === form.destinoId) ? form.destinoId : (destinos.find((a) => a.id !== form.almacenId) ?? destinos[0])?.id ?? "";

  const elegirAlmacen = (almacenId: string) => {
    setForm((f) => ({ ...f, almacenId, ubicacionId: "", ubicacionDestinoId: "" }));
    setElegido(null);
  };
  const elegirOrigen = (clave: string) => {
    setElegido(clave);
    setForm((f) => ({ ...f, lote: "", ubicacionId: "" }));
  };

  async function registrar() {
    if (!productoId) throw new Error("Selecciona un artículo.");
    // En un recuento, cero es una respuesta: no queda nada.
    if (!form.cantidad.trim() || (!ajuste && !(Number(form.cantidad) > 0))) throw new Error("Indica una cantidad mayor que cero.");
    if (traspaso && !destinoId) throw new Error("Sin otro almacén o ubicación de destino.");
    const deLotes = porLotes ? cuerpoLotes(lotes, Number(form.cantidad), reglas, articulo?.nombre ?? "") : null;
    const lote = hueco ? hueco.lote : form.lote.trim() || null;
    const ubicacionId = hueco ? hueco.ubicacionId : form.ubicacionId || null;
    const base = {
      productoId, cantidad: Number(form.cantidad), fecha: form.fecha || null, lote, motivo: form.motivo.trim() || null, referencia: form.referencia.trim() || null,
      ...((tipo === "salida" || traspaso) && { repartir: !hueco }),
    };
    await api.post(`/inventario/${tipo}`, traspaso
      ? { ...base, almacenOrigenId: form.almacenId, almacenDestinoId: destinoId, ubicacionOrigenId: ubicacionId, ubicacionDestinoId: form.ubicacionDestinoId || null }
      : {
          ...base, almacenId: form.almacenId, ubicacionId,
          ...(deLotes && { lote: null, lotes: deLotes }),
          ...(entrada && { costeUnitario: form.coste.trim() ? Number(form.coste) : null, caducidad: porLotes ? null : form.caducidad || null }),
        });
    onRegistrado();
  }

  /** Cada caja leída suma sus unidades a su lote; un número de serie se añade a la lista. */
  function leido(l: ArticuloLeido) {
    const mismo = productoId === l.producto.id;
    sumarLeido(setForm)(l);
    setElegido(null);
    if (!entrada) return;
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

  function selectorUbicacion(id: string, etiqueta: string, almacen: string, campo: "ubicacionId" | "ubicacionDestinoId", conHabitual: boolean, ancho?: 4) {
    const habitual = conHabitual ? habitualEn(habituales, almacen) : undefined;
    return conUbicaciones(almacen) && (
      <Campo etiqueta={etiqueta} id={id} ancho={ancho}>
        <select id={id} value={form[campo]} onChange={poner(campo)}>
          <option value="">{habitual ? `Habitual: ${habitual.ubicacionCodigo}` : "Sin ubicación"}</option>
          {ubicacionesDeEntrada(ubicaciones).filter((u) => u.almacenId === almacen).map((u) => <option key={u.id} value={u.id}>{nombreUbicacion(u)}</option>)}
        </select>
      </Campo>
    );
  }

  const nombreLote = reglas.trazabilidad === "Serie" ? "Número de serie" : "Lote";
  const almacen = almacenes.find((a) => a.id === form.almacenId);
  const diferencia = ajuste && form.cantidad.trim() && origen !== OTRO ? Math.round((Number(form.cantidad) - enOrigen) * 1000) / 1000 : 0;
  const reservado = enAlmacen?.reservado ?? 0;

  return (
    <Modal titulo={`${MOVIMIENTOS[tipo].titulo} · ${fijo ? fijo.nombre : almacen?.nombre ?? ""}`} ancho={porLotes ? 760 : 680} onGuardar={registrar} onCerrar={onCerrar} textoGuardar="Registrar">
      {/* El código de barras elige el artículo y pone la cantidad que lleve (una caja, sus unidades) y su lote. */}
      {!fijo && <LectorCodigos textoBoton="Leer" onLeido={leido} />}
      <div className="rejilla">
        {!fijo && (
          <Campo etiqueta="Artículo" id="mv_prod" ancho={6}>
            <select id="mv_prod" value={productoId} onChange={(e) => { setForm((f) => ({ ...f, productoId: e.target.value, lote: "", ubicacionId: "" })); setElegido(null); setLotes([loteVacio()]); }}>
              {articulos.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta={traspaso ? "Desde el almacén" : "Almacén"} id="mv_almacen">
          <select id="mv_almacen" value={form.almacenId} onChange={(e) => elegirAlmacen(e.target.value)}>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{textoAlmacen(a)}</option>)}
          </select>
        </Campo>
        {!entrada && (
          <Campo etiqueta={ajuste ? "Cantidad contada" : "Origen"} id="mv_origen" ancho={4}>
            <select id="mv_origen" value={origen} onChange={(e) => elegirOrigen(e.target.value)}>
              {!ajuste && <option value="">{automatico}</option>}
              {huecos.map((h) => <option key={claveHueco(h)} value={claveHueco(h)}>{describirHueco(h, unidad)}</option>)}
              {ajuste && <option value={OTRO}>{huecos.length > 0 ? `Otra ubicación u otro ${nombreLote.toLowerCase()}` : "Artículo no previsto"}</option>}
            </select>
            {hay && !ajuste && (
              <p className="nota-campo">
                {huecos.length === 0 ? `Sin existencias en ${almacen?.nombre ?? "este almacén"}.` : `Existencias: ${cantidadCon(enOrigen, unidad)}${reservado > 0 ? `; en reservas, ${cantidadCon(reservado, unidad)}` : ""}.`}
              </p>
            )}
          </Campo>
        )}
        {traspaso && destinos.length > 0 && (
          <>
            <Campo etiqueta="Almacén destino" id="mv_dest">
              <select id="mv_dest" value={destinoId} onChange={(e) => setForm((f) => ({ ...f, destinoId: e.target.value, ubicacionDestinoId: "" }))}>
                {destinos.map((a) => <option key={a.id} value={a.id}>{a.id === form.almacenId ? `${a.nombre}, a otra ubicación` : a.nombre}</option>)}
              </select>
            </Campo>
            {selectorUbicacion("mv_ubides", "A la ubicación", destinoId, "ubicacionDestinoId", destinoId !== form.almacenId, 4)}
          </>
        )}
        {(entrada || origen === OTRO) && selectorUbicacion("mv_ubi", "Ubicación", form.almacenId, "ubicacionId", entrada)}
        {((entrada && !porLotes) || origen === OTRO) && (
          <Campo etiqueta={nombreLote} id="mv_lote"><input id="mv_lote" className="mono" maxLength={80} value={form.lote} onChange={poner("lote")} /></Campo>
        )}
        <Campo etiqueta={`${ajuste ? "Cantidad contada" : "Cantidad"}${unidad ? ` (${unidad})` : ""}`} id="mv_cant">
          <input id="mv_cant" type="number" step="0.001" min="0" value={form.cantidad} onChange={poner("cantidad")} />
          {diferencia !== 0 && <p className="nota-campo">Diferencia: {diferencia > 0 ? "+" : "−"}{cantidadCon(Math.abs(diferencia), unidad)}</p>}
        </Campo>
        <Campo etiqueta="Fecha" id="mv_fecha"><input id="mv_fecha" type="date" value={form.fecha} onChange={poner("fecha")} /></Campo>
        {entrada && (
          <>
            <Campo etiqueta="Coste unitario (€)" id="mv_coste"><input id="mv_coste" type="number" step="0.0001" min="0" value={form.coste} onChange={poner("coste")} /></Campo>
            {!porLotes && <Campo etiqueta="Caducidad" id="mv_cad"><input id="mv_cad" type="date" value={form.caducidad} disabled={!form.lote.trim()} onChange={poner("caducidad")} /></Campo>}
          </>
        )}
        <Campo etiqueta="Motivo" id="mv_motivo" ancho={4}><input id="mv_motivo" maxLength={200} value={form.motivo} onChange={poner("motivo")} /></Campo>
        <Campo etiqueta="Referencia" id="mv_ref"><input id="mv_ref" maxLength={120} value={form.referencia} onChange={poner("referencia")} /></Campo>
      </div>
      {porLotes && <EditorLotes id="mv" filas={lotes} onCambio={setLotes} reglas={reglas} entra={Number(form.cantidad) || 0} dia={form.fecha || hoyIso()} articulo={articulo?.nombre ?? ""} />}
      {entrada && <p className="nota-campo">Sin coste, la entrada se valora al coste vigente del artículo.</p>}
    </Modal>
  );
}
