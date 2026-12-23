import { useEffect, useState } from "react";
import { cuantasUbicaciones, cuerpoSerie, formularioSerieVacio, serieEscrita, type FormularioSerie, type SerieUbicaciones } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { Campo } from "./Ficha";
import { CamposComunes } from "./FichaUbicacion";
import { Modal } from "./Modal";

interface Props { almacenId: string; onCerrar: () => void; onCreadas: (cuantas: number) => void }

/** Da de alta de una vez las ubicaciones de un pasillo o de una zona entera, enseñando antes cuáles salen. */
export function SerieDeUbicaciones({ almacenId, onCerrar, onCreadas }: Props) {
  const [form, setForm] = useState<FormularioSerie>(formularioSerieVacio);
  const [previo, setPrevio] = useState<SerieUbicaciones | null>(null);
  const [error, setError] = useState("");
  const ruta = `/inventario/almacenes/${almacenId}/ubicaciones/serie`;
  const poner = (cambio: Partial<FormularioSerie>) => setForm((f) => ({ ...f, ...cambio }));
  const parte = (campo: "zona" | "pasillos" | "estanterias" | "alturas" | "huecos" | "separador", etiqueta: string, maximo = 60) => (
    <Campo etiqueta={etiqueta} id={`se_${campo}`} ancho={1}><input id={`se_${campo}`} className="mono" autoComplete="off" maxLength={maximo} value={form[campo]} onChange={(e) => poner({ [campo]: e.target.value })} /></Campo>
  );

  useEffect(() => {
    setError("");
    if (!serieEscrita(form)) return setPrevio(null);
    let vigente = true;
    const espera = setTimeout(() => {
      Promise.resolve().then(() => api.post<SerieUbicaciones>(ruta, cuerpoSerie(form, true)))
        .then((r) => vigente && setPrevio(r ?? null))
        .catch((e: Error) => { if (vigente) { setPrevio(null); setError(e.message); } });
    }, 300);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [form, ruta]);

  async function crear() {
    if (!serieEscrita(form)) throw new Error("Indica al menos los pasillos, las estanterías o los huecos.");
    const r = await api.post<SerieUbicaciones>(ruta, cuerpoSerie(form, false));
    if (!r?.nuevas.length) throw new Error("Todas esas ubicaciones ya existen.");
    onCreadas(r.nuevas.length);
  }

  const n = previo?.nuevas.length ?? 0;
  return (
    <Modal titulo="Crear varias ubicaciones" ancho={820} onGuardar={crear} onCerrar={onCerrar} textoGuardar={n > 0 ? `Crear ${cuantasUbicaciones(n)}` : "Crear"}>
      <div className="rejilla">
        <div className="campo ancho-6"><p className="nota-campo">En cada parte, un tramo (1-4, A-F, 01-12), varios separados por comas o un solo valor. La que no uses, en blanco.</p></div>
        {parte("zona", "Zona", 20)}{parte("pasillos", "Pasillos")}{parte("estanterias", "Estanterías")}{parte("alturas", "Alturas")}{parte("huecos", "Huecos")}{parte("separador", "Separador", 3)}
        <CamposComunes prefijo="se" form={form} onCambio={poner} />
        <Campo etiqueta="El recorrido empieza en" id="se_orden"><input id="se_orden" className="num" inputMode="numeric" autoComplete="off" value={form.ordenDesde} onChange={(e) => poner({ ordenDesde: e.target.value })} /></Campo>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {previo && (
        <div className="previo-serie" aria-live="polite">
          <p><strong>{n > 0 ? cuantasUbicaciones(n) : "Ninguna nueva"}</strong>{previo.existentes.length > 0 && `, y ${previo.existentes.length.toLocaleString("es-ES")} que ya ${previo.existentes.length === 1 ? "existe y se deja" : "existen y se dejan"} como ${previo.existentes.length === 1 ? "está" : "están"}`}</p>
          {n > 0 && <p className="mono">{n <= 12 ? previo.nuevas.join("  ") : `${previo.nuevas.slice(0, 8).join("  ")}  …  ${previo.nuevas.slice(-3).join("  ")}`}</p>}
        </div>
      )}
    </Modal>
  );
}
