--Enko Mate (79720)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DESTROY+CATEGORY_TOEXTRA)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.desfilter(c)
	return c:IsFaceup() and Era.EcM.IsMonsterCard(c) and c:IsDestructable()
end
function s.exfilter(c,dc)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
		and c:GetOriginalCode()~=dc:GetOriginalCode()
		and (c:SharesSetCard(dc,SET_ECM) or c:SharesSetCard(dc))
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.desfilter,tp,LOCATION_ONFIELD,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,LOCATION_ONFIELD)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local dg=Duel.SelectMatchingCard(tp,s.desfilter,tp,LOCATION_ONFIELD,0,1,1,nil)
	local dc=dg:GetFirst()
	if not dc or Duel.Destroy(dc,REASON_EFFECT)==0 then return end
	local g1=Duel.GetMatchingGroup(s.exfilter,tp,LOCATION_DECK,0,nil,dc)
	local g2=Duel.GetMatchingGroup(s.exfilter,tp,0,LOCATION_DECK+LOCATION_EXTRA,nil,dc)
	g1:Merge(g2)
	if #g1>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local sg=g1:Select(tp,1,1,nil)
		local tc=sg:GetFirst()
		if tc then
			local fromOppDeck=tc:IsControler(1-tp) and tc:IsLocation(LOCATION_DECK)
			local fromMyDeck=tc:IsControler(tp) and tc:IsLocation(LOCATION_DECK)
			Era.NotifyCards(tp,dc,{tc})
			Stage.Notify("duel:79720:intro",tp,Era.OriginCode(dc),0,1,Era.OriginOwner(tc),Era.OriginCode(tc))
			Era.EcM.SendToMyExtra(tc,tp,REASON_EFFECT,true,e:GetHandler())
			if fromOppDeck then Duel.ShuffleDeck(1-tp) end
			if fromMyDeck then Duel.ShuffleDeck(tp) end
		end
	end
end
