import { useState } from "react";
import type { Articulo } from "../lib/articulos";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import {
  actividadDe, CONCEPTOS, CONCEPTOS_A_MANO, DECISIONES, kilosDe, MOTIVOS_DEVOLUCION, nombreRegimen, regimenesDelApunte, terceroDe,
  type ActividadPlastico, type ConceptoPlastico, type DatosApunte,
} from "../lib/modelo592";
import { CLAVES_PLASTICO, cuotaPlastico, type ClavePlastico, type RegimenPlastico } from "../lib/plastico";
import { numeroDeTexto } from "../lib/tabla";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

export interface ApunteAbierto {
  actividad: ActividadPlastico;
  /** Si se corrige uno. */
  id?: string;
  datos?: Partial<DatosApunte>;
}

const texto = (n: number | undefined) => (n ? String(n).replace(".", ",") : "");

/** Un apunte a mano en el libro del impuesto: lo que no sale de ningún documento, o lo que se decide sobre uno. */
export function ApuntePlastico({ apunte, onGuardado, onCerrar }: { apunte: ApunteAbierto; onGuardado: (mensaje: string) => void; onCerrar: () => void }) {
  const { actividad, id, datos = {} } = apunte;
  const decision = actividad === "Fabricante" && !!datos.documentoId;
  const conceptos = decision ? DECISIONES.map((d) => d.concepto) : CONCEPTOS_A_MANO[actividad];
  const [concepto, setConcepto] = useState<ConceptoPlastico>(datos.concepto ?? conceptos[0]);
  const [clave, setClave] = useState<ClavePlastico>(datos.clave ?? "Envase");
  const [regimen, setRegimen] = useState<RegimenPlastico>(datos.regimen ?? regimenesDelApunte(concepto, clave)[0]);
  const [producto, setProducto] = useState(datos.productoId ? { id: datos.productoId, nombre: datos.articulo ?? "" } : null);
  const [porUnidad, setPorUnidad] = useState<Articulo | null>(null);
  const [unidades, setUnidades] = useState("");
  const [f, setF] = useState({
    fecha: datos.fecha ?? hoyIso(), articulo: datos.articulo ?? "", kg: texto(datos.kg), kgNoReciclado: texto(datos.kgNoReciclado), justificante: datos.justificante ?? "",
    tercero: datos.tercero ?? "", nif: datos.nif ?? "", motivo: datos.motivo ?? "d",
  });
  const set = (c: Partial<typeof f>) => setF((x) => ({ ...x, ...c }));

  // Cada concepto y cada clase de producto admite unas formas de tributar: si la elegida ya no vale, la primera.
  const ajustar = (c: ConceptoPlastico, k: ClavePlastico) => setRegimen((r) => (regimenesDelApunte(c, k).includes(r) ? r : regimenesDelApunte(c, k)[0]));
  const regimenes = regimenesDelApunte(concepto, clave);
  const tercero = terceroDe(concepto);
  const noReciclado = numeroDeTexto(f.kgNoReciclado) ?? 0;
  const deduce = concepto === "Devolucion" || concepto === "EnvioFuera" || concepto === "Destruccion" || concepto === "Solicitud";
  const tributa = regimen === "Sujeto" && (concepto === "Entrega" || concepto === "Adquisicion");

  function elegir(a: Articulo) {
    setProducto({ id: a.id, nombre: a.nombre });
    set({ articulo: a.nombre });
    if (!a.plastico) return setPorUnidad(null);
    setClave(a.plastico.clave);
    ajustar(concepto, a.plastico.clave);
    setPorUnidad(a);
    if (unidades) ponerUnidades(unidades, a);
  }

  function ponerUnidades(valor: string, a = porUnidad) {
    setUnidades(valor);
    const n = numeroDeTexto(valor);
    if (!a?.plastico || !n) return;
    const k = kilosDe(a.plastico, n);
    set({ kg: texto(k.kg), kgNoReciclado: texto(k.kgNoReciclado) });
  }

  async function guardar() {
    const cuerpo: DatosApunte = {
      actividad, concepto, fecha: f.fecha, clave, productoId: producto?.id ?? null, articulo: f.articulo.trim(), kg: numeroDeTexto(f.kg) ?? 0, kgNoReciclado: numeroDeTexto(f.kgNoReciclado) ?? 0, regimen,
      justificante: f.justificante.trim(), tercero: tercero && f.tercero.trim() ? f.tercero.trim() : null, nif: tercero && f.nif.trim() ? f.nif.trim() : null, documentoId: datos.documentoId ?? null,
      motivo: actividad === "Devolucion" ? f.motivo : null,
    };
    if (!cuerpo.fecha) throw new Error("Indica la fecha del apunte.");
    await (id ? api.put(`/impuesto-plastico/apuntes/${id}`, cuerpo) : api.post("/impuesto-plastico/apuntes", cuerpo));
    onGuardado(id ? "Apunte corregido." : "Registrado en el libro.");
  }

  return (
    <Modal titulo={`${id ? "Corregir apunte" : decision ? "Destino de lo devuelto" : "Nuevo apunte"} · ${actividadDe(actividad).modelo}`} ancho={760} onCerrar={onCerrar} onGuardar={guardar} textoGuardar={id ? "Guardar" : "Registrar"}>
      <div className="rejilla">
        <Campo etiqueta={actividad === "Devolucion" ? "Motivo" : "Tipo"} id="ap_concepto" ancho={4}>
          {actividad === "Devolucion" ? (
            <select id="ap_concepto" value={f.motivo} onChange={(e) => set({ motivo: e.target.value })}>
              {MOTIVOS_DEVOLUCION.filter((m) => !m.sinEnvase || clave !== "Envase").map((m) => <option key={m.valor} value={m.valor}>{m.valor}) {m.nombre}</option>)}
            </select>
          ) : (
            <select id="ap_concepto" value={concepto} onChange={(e) => { const c = e.target.value as ConceptoPlastico; setConcepto(c); ajustar(c, clave); }}>
              {decision ? DECISIONES.map((d) => <option key={d.concepto} value={d.concepto}>{d.nombre}</option>) : conceptos.map((c) => <option key={c} value={c}>{CONCEPTOS[c]}</option>)}
            </select>
          )}
        </Campo>
        <Campo etiqueta="Fecha" id="ap_fecha" obligatorio><input id="ap_fecha" type="date" max={hoyIso()} value={f.fecha} onChange={(e) => set({ fecha: e.target.value })} /></Campo>

        {!decision && (
          <Campo etiqueta="Artículo" id="ap_buscar" ancho={4}>
            {producto ? (
              <div className="elegido">
                <span>{producto.nombre}</span>
                <button type="button" className="enlace" onClick={() => { setProducto(null); setPorUnidad(null); setUnidades(""); }}>Cambiar</button>
              </div>
            ) : <BuscadorArticulo id="ap_buscar" onElegir={elegir} />}
          </Campo>
        )}
        {porUnidad?.plastico && (
          <Campo etiqueta={`Cantidad (${porUnidad.unidad})`} id="ap_unidades"><input id="ap_unidades" className="num" inputMode="decimal" value={unidades} onChange={(e) => ponerUnidades(e.target.value)} /></Campo>
        )}
        <Campo etiqueta="Descripción en el libro" id="ap_articulo" ancho={6} obligatorio><input id="ap_articulo" maxLength={200} value={f.articulo} onChange={(e) => set({ articulo: e.target.value })} /></Campo>
        <Campo etiqueta="Clase de producto" id="ap_clave" ancho={3}>
          <select id="ap_clave" value={clave} onChange={(e) => { const k = e.target.value as ClavePlastico; setClave(k); ajustar(concepto, k); if (k === "Envase" && f.motivo === "g") set({ motivo: "d" }); }}>
            {CLAVES_PLASTICO.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        {regimenes.length > 1 && (
          <Campo etiqueta="Tratamiento fiscal" id="ap_regimen" ancho={3}>
            <select id="ap_regimen" value={regimen} onChange={(e) => setRegimen(e.target.value as RegimenPlastico)}>
              {regimenes.map((r) => <option key={r} value={r}>{nombreRegimen(r)}</option>)}
            </select>
          </Campo>
        )}
        <Campo etiqueta="Kilos de plástico" id="ap_kg" ancho={regimenes.length > 1 ? 2 : 3} obligatorio><input id="ap_kg" className="num" inputMode="decimal" value={f.kg} onChange={(e) => set({ kg: e.target.value })} /></Campo>
        <Campo etiqueta="De ellos, no reciclados" id="ap_no_reciclado" ancho={regimenes.length > 1 ? 2 : 3} obligatorio><input id="ap_no_reciclado" className="num" inputMode="decimal" value={f.kgNoReciclado} onChange={(e) => set({ kgNoReciclado: e.target.value })} /></Campo>
        <Campo etiqueta="Justificante" id="ap_justificante" ancho={regimenes.length > 1 ? 2 : 3} obligatorio><input id="ap_justificante" maxLength={60} value={f.justificante} onChange={(e) => set({ justificante: e.target.value })} /></Campo>
        {tercero && (
          <>
            <Campo etiqueta={tercero} id="ap_tercero" ancho={4}><input id="ap_tercero" maxLength={200} value={f.tercero} onChange={(e) => set({ tercero: e.target.value })} /></Campo>
            <Campo etiqueta="NIF o NIF-IVA" id="ap_nif"><input id="ap_nif" maxLength={20} value={f.nif} onChange={(e) => set({ nif: e.target.value })} /></Campo>
          </>
        )}
        <p className="nota-campo nota-fila" role="note">
          {decision ? DECISIONES.find((d) => d.concepto === concepto)?.efecto
            : deduce ? <>{actividad === "Devolucion" ? "A solicitar" : "A deducir"}: {eur(cuotaPlastico(noReciclado))}.</>
              : tributa ? <>Suma {eur(cuotaPlastico(noReciclado))} de cuota.</>
                : "Sin efecto en la cuota."}
        </p>
      </div>
    </Modal>
  );
}
