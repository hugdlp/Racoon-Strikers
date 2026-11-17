namespace Assets.Scripts.Items
{
    /// <summary>Objets ramassables (bouton X). Chaque objet a sa fiche dans le Notion « Objets » et ses réglages dans <see cref="ItemsConfig"/></summary>
    public enum ItemKind
    {
        None,
        /// <summary>Boisson énergisante : vitesse et dash plus rapides pendant quelques secondes</summary>
        EnergyDrink,
        /// <summary>Barre de chocolat : tirs plus forts, mais déplacement et dash plus lents</summary>
        Chocolate,
        /// <summary>Lance-conserve : projectile en ligne droite, l'adversaire touché est éjecté et sort du jeu un moment</summary>
        CanThrower,
        /// <summary>Pétard : lancé en cloche, explose dans une zone (lanceur compris), met KO, repousse les joueurs et souffle le palet</summary>
        Firecracker,
        /// <summary>Palet leurre : le prochain tir part en double, un vrai et un faux identiques</summary>
        Decoy,
        /// <summary>Caddie : poussé, posé comme bouclier, lancé en dashant dedans pour enfermer un adversaire</summary>
        Cart,
        /// <summary>Batte de baseball : un seul coup, tout ce qui est touché (palet, objets, adversaires) part tout droit</summary>
        Bat,
    }
}
