interface Opcion { id: string; nombre: string; activo?: boolean }

interface Props {
  id: string;
  valores: string[];
  opciones: Opcion[];
  onCambio: (valores: string[]) => void;
  /** Lo que dice el desplegable para poner otra. */
  anadir: string;
}

/** Varios de un maestro: los puestos, que se quitan con su aspa, y un desplegable con los que quedan. */
export function SelectorVarios({ id, valores, opciones, onCambio, anadir }: Props) {
  const quedan = opciones.filter((o) => o.activo !== false && !valores.includes(o.id));
  return (
    <div className="selector-varios">
      {valores.map((v) => {
        const nombre = opciones.find((o) => o.id === v)?.nombre ?? v;
        return (
          <span key={v} className="elegido-varios">
            {nombre}
            <button type="button" aria-label={`Quitar ${nombre}`} onClick={() => onCambio(valores.filter((x) => x !== v))}>✕</button>
          </span>
        );
      })}
      {(quedan.length > 0 || valores.length === 0) && (
        <select id={id} value="" onChange={(e) => e.target.value && onCambio([...valores, e.target.value])}>
          <option value="">{anadir}</option>
          {quedan.map((o) => <option key={o.id} value={o.id}>{o.nombre}</option>)}
        </select>
      )}
    </div>
  );
}
