local s,id=GetID()
local S=Era.Swarm
function s.filter(tc) return tc:IsSetCard(SET_INFESTATION) and tc:IsType(TYPE_SPELL) and tc:IsAbleToHand() end
function s.initial_effect(c)
	S.trigger(c,EVENT_SUMMON_SUCCESS,0,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
	end,function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		S.add(Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil),tp)
	end)
	S.trigger(c,EVENT_LEAVE_FIELD,1,nil,function(e,tp)
		S.add(Group.FromCards(Duel.CreateToken(tp,128162)),tp)
	end)
	S.ritual(c,RACE_SEA_CREATURE)
end
