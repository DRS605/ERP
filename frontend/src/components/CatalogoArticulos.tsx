import { useState } from "react";
import { api } from "../lib/cliente";
import { descargarListado } from "../lib/listadoTerceros";
import { EnviarCorreo } from "./EnviarCorreo";
import { Modal } from "./Modal";

type FormatoCatalogo = "DosColumnas" | "TresColumnas" | "Lista";
interface Opciones {
  formato: FormatoCatalogo; titulo: string; precios: boolean; codigo: boolean; codigoBarras: boolean; conMarca: boolean; descripcion: boolean; unidades: boolean; caracteristicas: boolean;
  portada: boolean; paginaPorFamilia: boolean; soloConFoto: boolean;
}

const INICIALES: Opciones = {
  formato: "DosColumnas", titulo: "", precios: true, codigo: true, codigoBarras: false, conMarca: true, descripcion: true, unidades: true, caracteristicas: true,
  portada: true, paginaPorFamilia: false, soloConFoto: false,
};
const LLEVA: [keyof Opciones, string][] = [
  ["precios", "Precio"], ["codigo", "Código"], ["conMarca", "Marca"], ["descripcion", "Descripción"], ["caracteristicas", "Características"], ["unidades", "Cajas y peso"], ["codigoBarras", "Código de barras"],
];
const ASPECTO: [keyof Opciones, string][] = [["portada", "Con portada"], ["paginaPorFamilia", "Cada familia en página nueva"], ["soloConFoto", "Solo los que tienen foto"]];

/** Con qué se piden al servidor las opciones, detrás de los filtros de la lista. */
export function consultaCatalogo(consulta: string, o: Opciones): string {
  const p = new URLSearchParams(consulta);
  for (const [clave, valor] of Object.entries(o)) {
    if (clave !== "titulo") p.set(clave, String(valor));
  }
  if (o.titulo.trim()) p.set("titulo", o.titulo.trim());
  return `?${p.toString()}`;
}

interface Props {
  /** Los filtros de la lista de precios (consulta de la API). */
  consulta: string;
  /** Con qué nombre se guarda. */
  archivo: string;
  emails: () => Promise<string[]>;
  /** Puede sacarlo por correo. */
  envia: boolean;
  agrupado: boolean;
  onEnviado: (email: string) => void;
  onCerrar: () => void;
}

/** Catálogo con las fotos de los artículos de la lista de precios: cómo se reparte, qué se enseña de cada uno y si se imprime o se manda. */
export function CatalogoArticulos({ consulta, archivo, emails, envia, agrupado, onEnviado, onCerrar }: Props) {
  const [o, setO] = useState<Opciones>(INICIALES);
  const [aQuien, setAQuien] = useState<string[] | null>(null);
  const cambiar = <K extends keyof Opciones>(clave: K, valor: Opciones[K]) => setO((x) => ({ ...x, [clave]: valor }));
  const casillas = (cuales: [keyof Opciones, string][]) => cuales.map(([clave, texto]) => (
    <label key={clave} className="casilla"><input type="checkbox" checked={!!o[clave]} onChange={(e) => cambiar(clave, e.target.checked as never)} /> {texto}</label>
  ));

  if (aQuien) {
    return (
      <EnviarCorreo titulo="Enviar el catálogo" asunto={o.titulo.trim() || "Catálogo"} emails={aQuien} cuerpo="Te enviamos nuestro catálogo." onCerrar={() => setAQuien(null)}
        onEnviar={async (correo) => {
          await api.post(`/informes/precios-venta/catalogo/correo${consultaCatalogo(consulta, o)}`, correo);
          onEnviado(correo.email);
        }} />
    );
  }
  return (
    <Modal titulo="Catálogo con fotos" ancho={640} textoGuardar="Imprimir catálogo" onCerrar={onCerrar}
      onGuardar={async () => {
        await descargarListado(`/informes/precios-venta/catalogo${consultaCatalogo(consulta, o)}`, archivo);
        onCerrar();
      }}>
      <div className="dialogo-etiquetas">
        <label htmlFor="ca_titulo">Título</label>
        <input id="ca_titulo" maxLength={80} placeholder="Catálogo" value={o.titulo} onChange={(e) => cambiar("titulo", e.target.value)} />
        <span className="etiqueta-bloque" id="ca_formato">Artículos por fila</span>
        <div className="segmentado" role="group" aria-labelledby="ca_formato">
          {([["DosColumnas", "Dos"], ["TresColumnas", "Tres"], ["Lista", "Uno, en lista"]] as [FormatoCatalogo, string][]).map(([valor, nombre]) => (
            <button key={valor} type="button" className={o.formato === valor ? "activo" : ""} aria-pressed={o.formato === valor} onClick={() => cambiar("formato", valor)}>{nombre}</button>
          ))}
        </div>
        <span className="etiqueta-bloque" id="ca_lleva">De cada artículo</span>
        <div className="opciones-etiquetas" role="group" aria-labelledby="ca_lleva">{casillas(LLEVA)}</div>
        <span className="etiqueta-bloque" id="ca_aspecto">Páginas</span>
        <div className="opciones-etiquetas" role="group" aria-labelledby="ca_aspecto">{casillas(ASPECTO.filter(([clave]) => clave !== "paginaPorFamilia" || agrupado))}</div>
        {envia && <button type="button" className="btn small secondary" onClick={() => void emails().then(setAQuien)}>Enviarlo por correo</button>}
      </div>
    </Modal>
  );
}
