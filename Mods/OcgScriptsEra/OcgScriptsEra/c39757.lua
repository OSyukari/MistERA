local s,id,S=c39757,39757,Era.Slime
function s.initial_effect(c)
	S.icejade(c,82777208)
	S.onSummon(c,0,CATEGORY_TOHAND+CATEGORY_SEARCH,function(e,tp)
		if S.icePlace(e,tp) then S.add(tp,S.choose(tp,s.search,LOCATION_DECK,0,HINTMSG_ATOHAND)) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
end
function s.search(c)
	return c:IsSetCard(SET_SLIME) and c:IsAbleToHand()
end
