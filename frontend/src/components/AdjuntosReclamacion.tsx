import { useEffect, useRef, useState, type DragEvent } from "react";
import { api } from "../lib/cliente";
import { fechaHora } from "../lib/format";
import { cuerpoAdjunto, TIPOS_ADJUNTO, type AdjuntoReclamacion, type ReclamacionVenta } from "../lib/reclamacionesVenta";
import { Confirmacion } from "./BajaTercero";

interface Props { reclamacion: ReclamacionVenta; puede: boolean; onCambio: (r: ReclamacionVenta) => void }

const tamano = (bytes: number) => (bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))}\u00a0KB` : `${(bytes / 1024 / 1024).toLocaleString("es-ES", { maximumFractionDigits: 1 })} MB`);

/** Las fotos y los documentos de una reclamación: se suben en cuanto se eligen o se arrastran, y se abren al pulsarlos. */
export function AdjuntosReclamacion({ reclamacion: r, puede, onCambio }: Props) {
  const entrada = useRef<HTMLInputElement>(null);
  const [subiendo, setSubiendo] = useState("");
  const [errores, setErrores] = useState<string[]>([]);
  const [encima, setEncima] = useState(false);
  const [quitando, setQuitando] = useState<AdjuntoReclamacion | null>(null);

  async function subir(ficheros: File[]) {
    if (ficheros.length === 0 || subiendo) return;
    const mal: string[] = [];
    for (const [i, f] of ficheros.entries()) {
      setSubiendo(ficheros.length === 1 ? "Subiendo…" : `Subiendo ${i + 1} de ${ficheros.length}…`);
      try {
        onCambio(await api.post<ReclamacionVenta>(`/reclamaciones-venta/${r.id}/adjuntos`, await cuerpoAdjunto(f)));
      } catch (e) {
        mal.push(e instanceof Error ? e.message : `No se pudo subir «${f.name}».`);
      }
    }
    setErrores([...new Set(mal)]);
    setSubiendo("");
    if (entrada.current) entrada.current.value = "";
  }
  const soltar = (e: DragEvent) => {
    e.preventDefault();
    setEncima(false);
    void subir([...e.dataTransfer.files]);
  };

  return (
    <div className={`adjuntos${encima ? " encima" : ""}`} onDragOver={puede ? (e) => { e.preventDefault(); setEncima(true); } : undefined} onDragLeave={() => setEncima(false)} onDrop={puede ? soltar : undefined}>
      {puede && (
        <p>
          <input ref={entrada} type="file" multiple accept={TIPOS_ADJUNTO} hidden aria-label="Elegir fotos o documentos" onChange={(e) => void subir([...(e.target.files ?? [])])} />
          <button type="button" className="btn small secondary" disabled={!!subiendo} onClick={() => entrada.current?.click()}>{subiendo || "Añadir fotos o PDF"}</button>
        </p>
      )}
      {errores.map((e) => <p key={e} className="aviso error" role="alert">{e}</p>)}
      {r.adjuntos.length === 0 ? <p className="vacio-ficha">Sin fotos ni documentos.</p> : (
        <ul className="galeria-adjuntos" aria-label="Fotos y documentos">
          {r.adjuntos.map((a) => <Adjunto key={a.id} adjunto={a} ruta={`/reclamaciones-venta/${r.id}/adjuntos/${a.id}`} onQuitar={puede ? () => setQuitando(a) : undefined} />)}
        </ul>
      )}
      {quitando && (
        <Confirmacion titulo={`Quitar «${quitando.nombre}»`} textoAceptar="Quitar" peligro onCancelar={() => setQuitando(null)}
          onAceptar={async () => { onCambio(await api.del<ReclamacionVenta>(`/reclamaciones-venta/${r.id}/adjuntos/${quitando.id}`)); setQuitando(null); }}>
          Se borra de la reclamación y no se puede recuperar.
        </Confirmacion>
      )}
    </div>
  );
}

function Adjunto({ adjunto: a, ruta, onQuitar }: { adjunto: AdjuntoReclamacion; ruta: string; onQuitar?: () => void }) {
  const [url, setUrl] = useState<string | null>(null);
  const [falla, setFalla] = useState(false);
  useEffect(() => {
    let creada: string | null = null;
    let vigente = true;
    api.archivo(ruta).then((b) => {
      if (!vigente) return;
      // El navegador lo abre como lo que dice el servidor que es, que lo mira por dentro.
      creada = URL.createObjectURL(new Blob([b], { type: a.tipo }));
      setUrl(creada);
    }).catch(() => vigente && setFalla(true));
    return () => { vigente = false; if (creada) URL.revokeObjectURL(creada); };
  }, [ruta, a.tipo]);
  return (
    <li>
      <a href={url ?? undefined} target="_blank" rel="noreferrer" className="miniatura" aria-label={`Abrir ${a.nombre}`}>
        {falla ? <span>No se pudo leer</span> : a.tipo === "application/pdf" ? <span className="es-pdf">PDF</span> : url ? <img src={url} alt={a.nombre} /> : <span>Cargando…</span>}
      </a>
      <strong title={a.nombre}>{a.nombre}</strong>
      <span className="dato-menor">{a.usuario}, {fechaHora(a.creadoEn)} · {tamano(a.tamano)}</span>
      {onQuitar && <button type="button" className="enlace" aria-label={`Quitar ${a.nombre}`} onClick={onQuitar}>Quitar</button>}
    </li>
  );
}
