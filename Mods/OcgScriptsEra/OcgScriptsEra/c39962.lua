local s,id=GetID()
local S=Era.Swarm
function s.mill(tc) return tc:IsSetCard(SET_SLAVELSWARM) and tc:IsType(TYPE_MONSTER) and tc:IsAbleToGrave() end
function s.recover(tc) return S.lswarm(tc) and tc:IsLevelBelow(4) and tc:IsAbleToHand() end
function s.initial_effect(c)
	S.trigger(c,EVENT_SUMMON_SUCCESS,0,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.mill,tp,LOCATION_DECK,0,1,nil) end
	end,function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		Duel.SendtoGrave(Duel.SelectMatchingCard(tp,s.mill,tp,LOCATION_DECK,0,1,1,nil),REASON_EFFECT)
	end)
	S.trigger(c,EVENT_LEAVE_FIELD,1,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.recover,tp,LOCATION_GRAVE,0,1,nil) end
	end,function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		S.add(Duel.SelectMatchingCard(tp,s.recover,tp,LOCATION_GRAVE,0,1,1,nil),tp)
	end)
	S.ritual(c,RACE_ELEMENTAL)
end
