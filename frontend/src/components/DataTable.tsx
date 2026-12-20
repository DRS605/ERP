import type { ReactNode } from "react";

export interface Columna<T> {
  clave: string;
  titulo: string;
  render: (fila: T) => ReactNode;
  numerica?: boolean;
}

interface Props<T> {
  columnas: Columna<T>[];
  filas: T[];
  claveFila: (fila: T) => string;
  vacio?: string;
  onFila?: (fila: T) => void;
}

/** Tabla de datos reutilizable, con estado vacío y filas clicables opcionales. */
export function DataTable<T>({ columnas, filas, claveFila, vacio = "Sin datos.", onFila }: Props<T>) {
  return (
    <div style={{ overflowX: "auto" }}>
      <table className="tabla-datos">
        <thead>
          <tr>
            {columnas.map((c) => (
              <th
                key={c.clave}
                className={c.numerica ? "num" : undefined}
              >
                {c.titulo}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {filas.length === 0 ? (
            <tr>
              <td colSpan={columnas.length} className="vacio">{vacio}</td>
            </tr>
          ) : (
            filas.map((fila) => (
              <tr
                key={claveFila(fila)}
                onClick={onFila ? () => onFila(fila) : undefined}
                className={onFila ? "clicable" : undefined}
              >
                {columnas.map((c) => (
                  <td key={c.clave} className={c.numerica ? "num" : undefined}>
                    {c.render(fila)}
                  </td>
                ))}
              </tr>
            ))
          )}
        </tbody>
      </table>
    </div>
  );
}
