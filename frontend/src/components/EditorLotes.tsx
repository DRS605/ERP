import { avisoCaducidad, caducidadPropuesta, loteVacio, seriesDe, type FilaLote, type ReglasLotes } from "../lib/lotes";
import { cantidad as conMiles, fecha } from "../lib/format";
import { numeroDeTexto } from "../lib/tabla";

interface Props {
  filas: FilaLote[];
  onCambio: (filas: FilaLote[]) => void;
  reglas: ReglasLotes;
  /** Lo que entra en total: con más de un lote, tienen que sumarlo. */
  entra: number;
  /** Día en que entra (ISO): desde él se cuenta la vida útil. */
  dia: string;
  /** Para distinguir los campos cuando hay varios artículos en pantalla. */
  articulo: string;
  /** Prefijo de los identificadores. */
  id: string;
  /** Al recibir de un proveedor: pide también el código que él le da. */
  deProveedor?: boolean;
  /** El día de fabricación ya se sabe: es `dia`. */
  sinFabricado?: boolean;
}

/** Los lotes (con su caducidad) o los números de serie de lo que entra de un artículo. */
export function EditorLotes({ filas, onCambio, reglas, entra, dia, articulo, id, deProveedor, sinFabricado }: Props) {
  const cambiar = (clave: string, cambio: Partial<FilaLote>) => onCambio(filas.map((f) => (f.clave === clave ? { ...f, ...cambio } : f)));
  const conFabricado = !!reglas.vidaUtilDias && !sinFabricado;
  const nota = (f: FilaLote) => {
    const propuesta = caducidadPropuesta(reglas, f.fabricado || dia);
    const aviso = avisoCaducidad(f.caducidad || propuesta, reglas, dia);
    return (
      <>
        {!f.caducidad && propuesta && <span className="dato-menor">Sin indicarla, {fecha(propuesta)}</span>}
        {aviso && <span className="aviso-lote" role="note">{aviso}</span>}
      </>
    );
  };

  if (reglas.trazabilidad === "Serie") {
    const f = filas[0] ?? loteVacio();
    const series = seriesDe(f.codigo);
    const repetido = series.find((s, i) => series.indexOf(s) !== i);
    return (
      <div className="editor-lotes editor-series">
        <div>
          <label htmlFor={`${id}_series`}>Números de serie de {articulo}, uno por línea</label>
          <textarea id={`${id}_series`} className="mono" rows={Math.min(8, Math.max(2, entra))} value={f.codigo} onChange={(e) => onCambio([{ ...f, codigo: e.target.value }])} />
          {entra > 0 && <span className="dato-menor">{series.length} de {conMiles(entra)}</span>}
          {repetido && <span className="aviso-lote" role="note">«{repetido}» está dos veces.</span>}
        </div>
        {(reglas.vidaUtilDias || f.caducidad) && (
          <div>
            {conFabricado && (
              <>
                <label htmlFor={`${id}_fab`}>Fabricados el</label>
                <input id={`${id}_fab`} type="date" value={f.fabricado} onChange={(e) => onCambio([{ ...f, fabricado: e.target.value }])} />
              </>
            )}
            <label htmlFor={`${id}_cad`}>Caducidad</label>
            <input id={`${id}_cad`} type="date" value={f.caducidad} onChange={(e) => onCambio([{ ...f, caducidad: e.target.value }])} />
            {nota(f)}
          </div>
        )}
      </div>
    );
  }

  const varios = filas.length > 1;
  const suma = Math.round(filas.reduce((t, f) => t + (numeroDeTexto(f.cantidad) ?? 0), 0) * 1e6) / 1e6;
  // El segundo lote se lleva lo que falta por repartir, que es lo que se iba a teclear.
  const otro = () => {
    const falta = Math.round((entra - suma) * 1e6) / 1e6;
    onCambio([...filas, loteVacio(suma > 0 && falta > 0 ? { cantidad: String(falta).replace(".", ",") } : {})]);
  };
  return (
    <div className="editor-lotes">
      <table className="tabla-ficha tabla-lineas" aria-label={`Lotes de ${articulo}`}>
        <thead>
          <tr><th>Lote</th>{varios && <th className="num">Cantidad</th>}{conFabricado && <th>Fabricado</th>}<th>Caducidad</th>{deProveedor && <th>Lote del proveedor</th>}{varios && <th aria-label="Quitar" />}</tr>
        </thead>
        <tbody>
          {filas.map((f, i) => (
            <tr key={f.clave}>
              <td data-titulo="Lote"><input id={`${id}_lote${i || ""}`} className="mono" maxLength={80} aria-label={`Lote${varios ? ` ${i + 1}` : ""} de ${articulo}`} value={f.codigo} onChange={(e) => cambiar(f.clave, { codigo: e.target.value })} /></td>
              {varios && <td data-titulo="Cantidad" className="num"><input className="num" inputMode="decimal" aria-label={`Cantidad del lote ${i + 1} de ${articulo}`} value={f.cantidad} onChange={(e) => cambiar(f.clave, { cantidad: e.target.value })} /></td>}
              {conFabricado && <td data-titulo="Fabricado"><input id={`${id}_fab${i || ""}`} type="date" aria-label={`Fabricación del lote${varios ? ` ${i + 1}` : ""} de ${articulo}`} disabled={!f.codigo.trim()} value={f.fabricado} onChange={(e) => cambiar(f.clave, { fabricado: e.target.value })} /></td>}
              <td data-titulo="Caducidad"><div><input id={`${id}_cad${i || ""}`} type="date" aria-label={`Caducidad del lote${varios ? ` ${i + 1}` : ""} de ${articulo}`} disabled={!f.codigo.trim()} value={f.caducidad} onChange={(e) => cambiar(f.clave, { caducidad: e.target.value })} />{f.codigo.trim() && nota(f)}</div></td>
              {deProveedor && <td data-titulo="Lote del proveedor"><input className="mono" maxLength={80} aria-label={`Lote del proveedor${varios ? ` ${i + 1}` : ""} de ${articulo}`} disabled={!f.codigo.trim()} value={f.loteProveedor} onChange={(e) => cambiar(f.clave, { loteProveedor: e.target.value })} /></td>}
              {varios && <td><button type="button" className="btn small ghost" aria-label={`Quitar el lote ${i + 1} de ${articulo}`} onClick={() => onCambio(filas.filter((x) => x.clave !== f.clave))}>✕</button></td>}
            </tr>
          ))}
        </tbody>
      </table>
      <div className="pie-lotes">
        <button type="button" className="btn small secondary" onClick={otro}>Otro lote</button>
        {varios && <span className={suma === entra ? "dato-menor" : "aviso-lote"}>Suman {conMiles(suma)} de {conMiles(entra)}</span>}
      </div>
    </div>
  );
}
