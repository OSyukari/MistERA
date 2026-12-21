local s,id,S=c39754,39754,Era.Slime
function s.initial_effect(c)
	local e=S.effect(c,0,EFFECT_TYPE_IGNITION,LOCATION_HAND,nil,CATEGORY_SPECIAL_SUMMON,function(e,tp)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local tc=S.choose(tp,s.bed,LOCATION_SZONE,LOCATION_SZONE,HINTMSG_SPSUMMON,e,tp)
		if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
			local a=Effect.CreateEffect(c)
			a:SetType(EFFECT_TYPE_SINGLE)
			a:SetCode(EFFECT_ADD_SETCODE)
			a:SetValue(SET_SLIME)
			a:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(a,true)
			Era.Trigger(c,"slime_seedbed",tc,300)
		end
	end)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsDiscardable() end
		Duel.SendtoGrave(c,REASON_COST+REASON_DISCARD)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.bed,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,PLAYER_ALL,LOCATION_SZONE)
	end)
	local r=S.effect(c,1,EFFECT_TYPE_IGNITION,LOCATION_GRAVE,nil,CATEGORY_SEARCH+CATEGORY_TOHAND,function(e,tp)
		S.add(tp,S.choose(tp,s.search,LOCATION_DECK,0,HINTMSG_ATOHAND))
	end)
	r:SetCost(S.returnCost)
	r:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
end
function s.bed(c,e,tp)
	return Era.IsSeedbed(c) and c:GetOriginalType()&TYPE_MONSTER~=0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.search(c)
	return not c:IsCode(id) and c:IsType(TYPE_MONSTER) and (c:IsSetCard(SET_SLIME) or c:IsSetCard(SET_PARASITE)) and c:IsAbleToHand()
end
