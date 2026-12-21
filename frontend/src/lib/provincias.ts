// Provincia de un código postal español: sus dos primeras cifras son el código INE de la provincia (01–52).
/** Las 52 provincias por su código INE (01–52), con el nombre oficial en sus lenguas. */
export const PROVINCIAS = [
  "Araba/Álava", "Albacete", "Alicante/Alacant", "Almería", "Ávila", "Badajoz", "Illes Balears", "Barcelona", "Burgos", "Cáceres",
  "Cádiz", "Castellón/Castelló", "Ciudad Real", "Córdoba", "A Coruña", "Cuenca", "Girona", "Granada", "Guadalajara", "Gipuzkoa",
  "Huelva", "Huesca", "Jaén", "León", "Lleida", "La Rioja", "Lugo", "Madrid", "Málaga", "Murcia",
  "Navarra", "Ourense", "Asturias", "Palencia", "Las Palmas", "Pontevedra", "Salamanca", "Santa Cruz de Tenerife", "Cantabria", "Segovia",
  "Sevilla", "Soria", "Tarragona", "Teruel", "Toledo", "Valencia/València", "Valladolid", "Bizkaia", "Zamora", "Zaragoza",
  "Ceuta", "Melilla",
];

/** Provincia de un código postal español (5 cifras, 01–52), o null si no lo es. */
export function provinciaDeCp(cp: string): string | null {
  const c = cp.replace(/\s/g, "");
  if (!/^\d{5}$/.test(c)) return null;
  const n = Number(c.slice(0, 2));
  return n >= 1 && n <= 52 ? PROVINCIAS[n - 1] : null;
}

/**
 * Al escribir el código postal de una dirección española se completa la provincia si está vacía
 * (o si era la que correspondía al código anterior), igual que hace el servidor al guardar.
 */
export function provinciaAlCambiarCp(cpNuevo: string, cpAnterior: string, provincia: string, pais: string): string {
  if ((pais || "ES") !== "ES") return provincia;
  const nueva = provinciaDeCp(cpNuevo);
  if (!nueva) return provincia;
  return provincia.trim() === "" || provincia === provinciaDeCp(cpAnterior) ? nueva : provincia;
}

/** Las provincias en orden alfabético, para elegir una en un filtro. */
export const provinciasOrdenadas = () => [...PROVINCIAS].sort((a, b) => a.localeCompare(b, "es"));
