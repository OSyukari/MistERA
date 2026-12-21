local s,id,S=c79750,79750,Era.Slime
function s.initial_effect(c)
	local a=S.effect(c,0,EFFECT_TYPE_ACTIVATE,nil,EVENT_FREE_CHAIN,CATEGORY_SEARCH+CATEGORY_TOHAND,function(e,tp)
		if c:IsRelateToEffect(e) and e:GetLabel()==1 then S.add(tp,S.choose(tp,s.search,LOCATION_DECK,0,HINTMSG_ATOHAND)) end
	end)
	a:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return true end
		e:SetLabel(0)
		if Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			e:SetLabel(1)
			Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
		end
	end)
	local e=S.effect(c,1,EFFECT_TYPE_IGNITION,LOCATION_SZONE,nil,CATEGORY_DRAW,function(e,tp)
		if c:IsRelateToEffect(e) and S.fromGY(e,tp,300) then
			Duel.BreakEffect()
			Duel.Draw(tp,1,REASON_EFFECT)
		end
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsPlayerCanDraw(tp,1) and S.hasGY(tp) end
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
	end)
end
function s.search(c)
	return c:IsSetCard(SET_SLIME) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
