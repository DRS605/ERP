import { useEffect, useMemo, useState } from "react";
import { textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import type { Familia } from "../lib/familias";
import { hoyIso } from "../lib/hoy";
import type { Almacen, Ubicacion } from "../lib/movimientosStock";
import { cuerpoRecuento, formularioRecuento, textoAlcance, type AlcanceRecuento, type FormularioRecuento, type Recuento } from "../lib/recuentos";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { SelectorVarios } from "./SelectorVarios";

interface Props {
  almacenes: Almacen[];
  almacenId: string;
  onAbierto: (r: Recuento) => void;
  onCerrar: () => void;
}

/** Abre un recuento: de qué almacén, qué se cuenta de él y cómo. Antes de abrirlo dice cuánto sale. */
export function NuevoRecuento({ almacenes, almacenId, onAbierto, onCerrar }: Props) {
  const [form, setForm] = useState<FormularioRecuento>(() => formularioRecuento(almacenId, hoyIso()));
  const [ubicaciones, setUbicaciones] = useState<(Ubicacion & { zona?: string | null })[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [alcance, setAlcance] = useState<{ sale?: AlcanceRecuento; error?: string } | null>(null);
  const poner = (cambio: Partial<FormularioRecuento>) => setForm((f) => ({ ...f, ...cambio }));
  const pasado = !!form.fecha && form.fecha < hoyIso();

  useEffect(() => {
    api.get<Familia[]>("/familias").then((l) => setFamilias(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, []);
  useEffect(() => {
    if (!form.almacenId) return;
    let vigente = true;
    api.get<Ubicacion[]>(`/inventario/ubicaciones?almacenId=${form.almacenId}`).then((l) => vigente && setUbicaciones(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [form.almacenId]);
  const zonas = useMemo(() => [...new Set(ubicaciones.map((u) => u.zona).filter((z): z is string => !!z))].sort((a, b) => a.localeCompare(b, "es")), [ubicaciones]);

  // Lo que sale, cuando se deja de tocar. La descripción no cambia lo que sale.
  const pedido = JSON.stringify({ ...cuerpoRecuento(form, hoyIso()), descripcion: null });
  useEffect(() => {
    if (!form.almacenId) return;
    let vigente = true;
    const espera = setTimeout(() => {
      api.post<AlcanceRecuento>("/inventario/recuentos/calcular", JSON.parse(pedido))
        .then((sale) => vigente && setAlcance({ sale })).catch((e: Error) => vigente && setAlcance({ error: e.message }));
    }, 250);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [pedido, form.almacenId]);

  async function abrir() {
    if (!form.almacenId) throw new Error("Selecciona un almacén.");
    onAbierto(await api.post<Recuento>("/inventario/recuentos", cuerpoRecuento(form, hoyIso())));
  }

  return (
    <Modal titulo="Nuevo recuento" ancho={760} textoGuardar="Abrir" onGuardar={abrir} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Almacén" id="rc_alm">
          <select id="rc_alm" value={form.almacenId} onChange={(e) => poner({ almacenId: e.target.value, zona: "", ubicacionDesde: "", ubicacionHasta: "" })}>
            {almacenes.map((a) => <option key={a.id} value={a.id}>{textoAlmacen(a)}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Existencias del día" id="rc_fecha">
          <input id="rc_fecha" type="date" max={hoyIso()} value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} />
        </Campo>
        <Campo etiqueta="Descripción" id="rc_desc"><input id="rc_desc" maxLength={200} value={form.descripcion} onChange={(e) => poner({ descripcion: e.target.value })} /></Campo>
      </div>
      {pasado && <p className="nota-campo">Se compara con las existencias al cierre de ese día. La regularización llevará esa fecha.</p>}

      <h3 className="seccion-ficha">Alcance</h3>
      <div className="rejilla">
        <Campo etiqueta="Zona" id="rc_zona">
          <select id="rc_zona" value={form.zona} onChange={(e) => poner({ zona: e.target.value })} disabled={zonas.length === 0}>
            <option value="">Todas</option>
            {zonas.map((z) => <option key={z} value={z}>{z}</option>)}
          </select>
        </Campo>
        {(["ubicacionDesde", "ubicacionHasta"] as const).map((campo) => (
          <Campo key={campo} etiqueta={campo === "ubicacionDesde" ? "Desde la ubicación" : "Hasta la ubicación"} id={`rc_${campo}`}>
            <select id={`rc_${campo}`} className="mono" value={form[campo]} onChange={(e) => poner({ [campo]: e.target.value })} disabled={ubicaciones.length === 0}>
              <option value="">{campo === "ubicacionDesde" ? "La primera" : "La última"}</option>
              {ubicaciones.map((u) => <option key={u.id} value={u.codigo}>{u.codigo}</option>)}
            </select>
          </Campo>
        ))}
        <Campo etiqueta="Familias" id="rc_familias" ancho={6}>
          <SelectorVarios id="rc_familias" anadir={form.familias.length ? "Añadir otra" : "Todas"} valores={form.familias} opciones={familias.map((f) => ({ id: f.id, nombre: f.rutaCompleta || f.nombre }))} onCambio={(v) => poner({ familias: v })} />
        </Campo>
        <Campo etiqueta="Artículos sueltos" id="rc_articulo" ancho={6}>
          <BuscadorArticulo id="rc_articulo" onElegir={(a) => setForm((f) => (f.articulos.some((x) => x.id === a.id) ? f : { ...f, articulos: [...f.articulos, { id: a.id, nombre: a.nombre }] }))} />
          {form.articulos.length > 0 && (
            <div className="selector-varios">
              {form.articulos.map((a) => (
                <span key={a.id} className="elegido-varios">{a.nombre}<button type="button" aria-label={`Quitar ${a.nombre}`} onClick={() => poner({ articulos: form.articulos.filter((x) => x.id !== a.id) })}>✕</button></span>
              ))}
            </div>
          )}
        </Campo>
        <Campo etiqueta="Sin recuento desde" id="rc_desde" ancho={3}><input id="rc_desde" type="date" max={hoyIso()} value={form.sinContarDesde} onChange={(e) => poner({ sinContarDesde: e.target.value })} /></Campo>
        <Campo etiqueta="Artículos con el recuento más antiguo" id="rc_cuantos" ancho={3}><input id="rc_cuantos" type="number" min="1" step="1" value={form.cuantos} onChange={(e) => poner({ cuantos: e.target.value })} /></Campo>
      </div>
      <p className="nota-campo" role="status">{alcance?.sale && textoAlcance(alcance.sale)}{alcance?.error}</p>

      <h3 className="seccion-ficha">Método de recuento</h3>
      <label className="casilla"><input type="checkbox" checked={form.ciego} onChange={(e) => poner({ ciego: e.target.checked })} /> Recuento a ciegas: sin mostrar las existencias teóricas hasta terminar</label>
      {!pasado && <label className="casilla"><input type="checkbox" checked={form.almacenEnMarcha} onChange={(e) => poner({ almacenEnMarcha: e.target.checked })} /> Con el almacén en funcionamiento: cada línea se compara con las existencias al registrarla</label>}
      <label className="casilla"><input type="checkbox" checked={form.incluirSinStock} onChange={(e) => poner({ incluirSinStock: e.target.checked })} /> Incluir ubicaciones con movimientos y sin existencias</label>
    </Modal>
  );
}
