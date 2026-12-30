/** The orders of a library as a grid, and those that shelves know too. The server does the sorting (BrowseEndpoints.cs, ShelvesEndpoints.cs). */
export const SORTS = [['name', 'Nom'], ['author', 'Auteur'], ['added', 'Date d\u2019ajout'], ['updated', 'Dernier ajout'], ['released', 'Dernière sortie'], ['year', 'Année'], ['rating', 'Note'], ['count', 'Nombre de tomes'], ['random', 'Aléatoire']] as const
export const SHELF_SORTS = [['name', 'Nom'], ['added', 'Dernier ajout'], ['year', 'Année'], ['count', 'Nombre de livres']] as const
