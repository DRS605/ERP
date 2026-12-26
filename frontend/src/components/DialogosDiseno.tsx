import { useCallback, useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { traducir, textosPropios, impreso, type DefinicionImpreso, type Diseno, type FichaDiseno, type ImagenImpreso, type TipoImpreso, type VersionDiseno } from "../lib/disenosImpresos";
import { DE_EJEMPLO, type Muestra } from "../lib/contextoDiseno";
import { cantidad, fecha, fechaHora } from "../lib/format";
import { OTROS_IDIOMAS } from "../lib/idiomas";
import { useToast } from "../lib/toast";
import { leerBase64 } from "../lib/verifactu";
import { Confirmacion } from "./BajaTercero";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

const mensaje = (e: unknown) => (e instanceof Error ? e.message : "No se ha podido.");

// ---------------------------------------------------------------------------- El documento de muestra

interface DocumentoEnLista { id: string; numeroCompleto?: string; numero?: string; clienteNombre?: string; proveedorNombre?: string; proveedores?: string[]; fecha?: string; fechaEmision?: string }
const numeroDe = (d: DocumentoEnLista) => d.numeroCompleto ?? d.numero ?? "";
const terceroDe = (d: DocumentoEnLista) => d.clienteNombre ?? d.proveedorNombre ?? d.proveedores?.join(", ") ?? "";
const LISTAS: Record<TipoImpreso, { ruta: string; en: string }> = {
  Presupuesto: { ruta: "/presupuestos/lista", en: "presupuestos" },
  PedidoVenta: { ruta: "/pedidos-venta/lista", en: "pedidos" },
  AlbaranVenta: { ruta: "/albaranes-venta", en: "albaranes" },
  Factura: { ruta: "/facturas/lista", en: "facturas" },
  DevolucionVenta: { ruta: "/devoluciones-venta", en: "devoluciones" },
  PedidoCompra: { ruta: "/compras/pedidos/lista", en: "pedidos" },
  AlbaranCompra: { ruta: "/compras/albaranes", en: "albaranes" },
  DevolucionCompra: { ruta: "/compras/devoluciones", en: "devoluciones" },
  PeticionOferta: { ruta: "/compras/peticiones-oferta/lista", en: "peticiones" },
};

/** Con qué documento de la empresa se ve el diseño: los últimos, o los que coincidan con lo que se busca. */
export function ElegirMuestra({ tipo, onElegir, onCerrar }: { tipo: TipoImpreso; onElegir: (m: Pick<Muestra, "documentoId" | "nombre">) => void; onCerrar: () => void }) {
  const [texto, setTexto] = useState("");
  const [lista, setLista] = useState<DocumentoEnLista[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    const { ruta, en } = LISTAS[tipo];
    const espera = setTimeout(() => {
      api.get<Record<string, DocumentoEnLista[]>>(`${ruta}${texto.trim() ? `?texto=${encodeURIComponent(texto.trim())}` : ""}`)
        .then((r) => { if (vigente) { setLista((Array.isArray(r?.[en]) ? r[en] : []).slice(0, 40)); setError(""); } }).catch((e: Error) => { if (vigente) setError(e.message); });
    }, texto ? 200 : 0);
    return () => { vigente = false; clearTimeout(espera); };
  }, [tipo, texto]);
  return (
    <Modal titulo="Documento de muestra" ancho={620} conEscape onCerrar={onCerrar}>
      <input type="search" aria-label="Buscar un documento" placeholder="Buscar" autoFocus value={texto} onChange={(e) => setTexto(e.target.value)} />
      {error && <p className="aviso error" role="alert">{error}</p>}
      <div className="elegir-muestra" role="group" aria-label={impreso(tipo).nombre}>
        <button type="button" onClick={() => onElegir(DE_EJEMPLO)}><strong>{DE_EJEMPLO.nombre}</strong></button>
        {lista?.map((d) => (
          <button key={d.id} type="button" onClick={() => onElegir({ documentoId: d.id, nombre: [numeroDe(d), terceroDe(d)].filter(Boolean).join(" · ") })}>
            <strong className="mono">{numeroDe(d)}</strong><span>{terceroDe(d)}</span><span className="dato-menor">{fecha(d.fechaEmision ?? d.fecha)}</span>
          </button>
        ))}
        {lista?.length === 0 && <p className="vacio-ficha">Sin documentos.</p>}
      </div>
    </Modal>
  );
}

// ---------------------------------------------------------------------------- Imágenes

/** La miniatura de una imagen, que se pide con la sesión. */
function Miniatura({ imagen }: { imagen: ImagenImpreso }) {
  const [url, setUrl] = useState("");
  useEffect(() => {
    let creada = "";
    let vigente = true;
    api.archivo(`/disenos-impresos/imagenes/${imagen.id}`).then((b) => {
      if (!vigente) return;
      creada = URL.createObjectURL(b);
      setUrl(creada);
    }).catch(() => undefined);
    return () => { vigente = false; if (creada) URL.revokeObjectURL(creada); };
  }, [imagen.id]);
  return url ? <img src={url} alt="" /> : <span className="sin-miniatura" />;
}

const tamano = (bytes: number) => (bytes >= 1024 * 1024 ? `${cantidad(Math.round((bytes / 1024 / 1024) * 10) / 10)} MB` : `${cantidad(Math.max(1, Math.round(bytes / 1024)))} KB`);

/** Las imágenes de los diseños de la empresa: se añaden, se renombran y se eliminan. Con `onElegir`, se elige una. */
export function GaleriaImagenes({ imagenes, onCambio, onElegir }: { imagenes: ImagenImpreso[] | null; onCambio: () => Promise<void> | void; onElegir?: (id: string | null) => void }) {
  const toast = useToast();
  const fichero = useRef<HTMLInputElement>(null);
  const [quitando, setQuitando] = useState<ImagenImpreso | null>(null);
  const [cambiando, setCambiando] = useState<{ imagen: ImagenImpreso; nombre: string } | null>(null);
  const [subiendo, setSubiendo] = useState(false);

  async function subir(f: File | undefined) {
    if (!f) return;
    setSubiendo(true);
    try {
      const nueva = await api.post<ImagenImpreso>("/disenos-impresos/imagenes", { nombre: f.name.replace(/\.[^.]+$/, ""), contenido: await leerBase64(f) });
      await onCambio();
      if (onElegir && nueva?.id) onElegir(nueva.id);
      else toast("Imagen añadida.", "ok");
    } catch (e) {
      toast(mensaje(e), "err");
    }
    setSubiendo(false);
    if (fichero.current) fichero.current.value = "";
  }

  return (
    <>
      <div className="acciones-pieza">
        <button type="button" className="btn small secondary" disabled={subiendo} onClick={() => fichero.current?.click()}>{subiendo ? "Añadiendo…" : "+ Añadir imagen"}</button>
        <input ref={fichero} type="file" accept="image/png,image/jpeg" hidden aria-label="Fichero de la imagen" onChange={(e) => void subir(e.target.files?.[0])} />
        <span className="dato-menor">PNG o JPG, hasta 2 MB</span>
      </div>
      {imagenes?.length === 0 && !onElegir && <p className="vacio-ficha">Sin imágenes.</p>}
      <ul className="galeria-imagenes" aria-label="Imágenes">
        {onElegir && <li><button type="button" className="imagen-galeria" onClick={() => onElegir(null)}><span className="sin-miniatura">Logotipo</span><strong>Logotipo de la empresa</strong></button></li>}
        {imagenes?.map((i) => (
          <li key={i.id}>
            {onElegir ? <button type="button" className="imagen-galeria" onClick={() => onElegir(i.id)}><Miniatura imagen={i} /><strong>{i.nombre}</strong></button> : <div className="imagen-galeria"><Miniatura imagen={i} /><strong>{i.nombre}</strong></div>}
            <span className="dato-menor">{`${i.ancho} × ${i.alto} px · ${tamano(i.tamano)}`}</span>
            <div className="acciones-pieza">
              <button type="button" className="btn small terciario" aria-label={`Cambiar el nombre de ${i.nombre}`} onClick={() => setCambiando({ imagen: i, nombre: i.nombre })}>Renombrar</button>
              <button type="button" className="btn small terciario peligro" aria-label={`Eliminar ${i.nombre}`} onClick={() => setQuitando(i)}>Eliminar</button>
            </div>
          </li>
        ))}
      </ul>
      {cambiando && (
        <Modal titulo="Nombre de la imagen" onCerrar={() => setCambiando(null)} onGuardar={async () => { await api.put(`/disenos-impresos/imagenes/${cambiando.imagen.id}`, { nombre: cambiando.nombre.trim() }); setCambiando(null); await onCambio(); }}>
          <Campo etiqueta="Nombre" id="img_nombre" ancho={6}><input id="img_nombre" autoFocus maxLength={80} value={cambiando.nombre} onChange={(e) => setCambiando({ ...cambiando, nombre: e.target.value })} /></Campo>
        </Modal>
      )}
      {quitando && (
        <Confirmacion titulo={`Eliminar «${quitando.nombre}»`} textoAceptar="Eliminar" peligro onCancelar={() => setQuitando(null)}
          onAceptar={async () => {
            try {
              await api.del(`/disenos-impresos/imagenes/${quitando.id}`);
              await onCambio();
            } catch (e) {
              toast(mensaje(e), "err");
            }
            setQuitando(null);
          }}>
          Las imágenes en uso no se pueden eliminar.
        </Confirmacion>
      )}
    </>
  );
}

/** Las imágenes de la empresa. */
export function useImagenes(): { imagenes: ImagenImpreso[] | null; releer: () => Promise<void> } {
  const [imagenes, setImagenes] = useState<ImagenImpreso[] | null>(null);
  const releer = useCallback(() => api.get<ImagenImpreso[]>("/disenos-impresos/imagenes").then((l) => setImagenes(Array.isArray(l) ? l : [])).catch(() => setImagenes([])), []);
  useEffect(() => void releer(), [releer]);
  return { imagenes, releer };
}

// ---------------------------------------------------------------------------- Versiones

/** Las versiones guardadas, de la última a la primera, para volver a una. */
export function VersionesDiseno({ id, actual, versiones, sinGuardar, onRecuperada, onCerrar }: { id: string; actual: number; versiones: VersionDiseno[]; sinGuardar: boolean; onRecuperada: (f: FichaDiseno) => void; onCerrar: () => void }) {
  const [elegida, setElegida] = useState<number | null>(null);
  const [error, setError] = useState("");
  async function recuperar(numero: number) {
    try {
      onRecuperada(await api.post<FichaDiseno>(`/disenos-impresos/${id}/versiones/${numero}/recuperar`));
    } catch (e) {
      setError(mensaje(e));
      setElegida(null);
    }
  }
  return (
    <Modal titulo="Versiones" ancho={680} conEscape={elegida === null} onCerrar={onCerrar}>
      {error && <p className="aviso error" role="alert">{error}</p>}
      <table className="tabla-ficha" aria-label="Versiones">
        <thead><tr><th className="num">Versión</th><th>Fecha</th><th>Usuario</th><th>Nota</th><th aria-label="Acciones" /></tr></thead>
        <tbody>
          {versiones.map((v) => (
            <tr key={v.numero}>
              <td data-titulo="Versión" className="num"><strong>{v.numero}</strong></td><td data-titulo="Fecha">{fechaHora(v.guardadoEn)}</td><td data-titulo="Usuario">{v.guardadoPor}</td><td data-titulo="Nota">{v.nota}</td>
              <td className="acciones-fila">{v.numero === actual ? <span className="pill ok">Actual</span> : <button type="button" className="btn small secondary" aria-label={`Recuperar la versión ${v.numero}`} onClick={() => setElegida(v.numero)}>Recuperar</button>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {elegida !== null && (
        <Confirmacion titulo={`Recuperar la versión ${elegida}`} textoAceptar="Recuperar" onAceptar={() => recuperar(elegida)} onCancelar={() => setElegida(null)}>
          {sinGuardar ? "Se guarda como una versión nueva. Los cambios sin guardar se descartan." : "Se guarda como una versión nueva. Las demás se conservan."}
        </Confirmacion>
      )}
    </Modal>
  );
}

// ---------------------------------------------------------------------------- Traducciones

/** Los textos propios del diseño en los demás idiomas. Los rótulos habituales ya se traducen solos. */
export function TraduccionesDiseno({ diseno, textos: estandar, onAceptar, onCerrar }: { diseno: Diseno; textos: DefinicionImpreso["textos"]; onAceptar: (d: Diseno["traducciones"]) => void; onCerrar: () => void }) {
  const [suyo, setSuyo] = useState(diseno);
  const [idioma, setIdioma] = useState(OTROS_IDIOMAS[0].codigo);
  const textos = textosPropios(diseno);
  const nombre = OTROS_IDIOMAS.find((i) => i.codigo === idioma)!.nombre;
  return (
    <Modal titulo="Traducciones" ancho={860} textoGuardar="Aceptar" onCerrar={onCerrar} onGuardar={() => onAceptar(suyo.traducciones)}>
      <div className="segmentado" role="group" aria-label="Idioma">
        {OTROS_IDIOMAS.map((i) => <button key={i.codigo} type="button" aria-pressed={i.codigo === idioma} className={i.codigo === idioma ? "activo" : undefined} onClick={() => setIdioma(i.codigo)}>{i.nombre}</button>)}
      </div>
      {textos.length === 0 ? <p className="vacio-ficha">Sin textos propios.</p> : (
        <table className="tabla-ficha tabla-traducciones" aria-label={`Traducciones: ${nombre}`}>
          <thead><tr><th>Español</th><th>{nombre}, estándar</th><th>{nombre}</th></tr></thead>
          <tbody>
            {textos.map((t) => (
              <tr key={t}>
                <td data-titulo="Español">{t}</td>
                <td data-titulo={`${nombre}, estándar`}>{estandar[t]?.[idioma]}</td>
                <td data-titulo={nombre}><textarea rows={t.length > 60 ? 3 : 1} aria-label={`${nombre}: ${t}`} value={suyo.traducciones[t]?.[idioma] ?? ""} onChange={(e) => setSuyo((d) => traducir(d, t, idioma, e.target.value))} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Modal>
  );
}
