local s,id=GetID()
local X=Era.Eyes
function s.host(tc) return tc:IsFaceup() and tc:IsSetCard(SET_ILLUSION_EYES) end
function s.back(tc) return tc:IsAbleToDeck() end
function s.initial_effect(c)
	X.trap(c)
	X.effect(c,EFFECT_TYPE_ACTIVATE,nil,EVENT_FREE_CHAIN,0,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
		local eq=X.pick(tp,X.femaleEquip,LOCATION_EXTRA,0,HINTMSG_EQUIP)
		if not X.attach(tp,eq,tc,false) then return end
		X.change(tc,c,EFFECT_INDESTRUCTABLE_BATTLE,1)
		X.change(tc,c,EFFECT_INDESTRUCTABLE_EFFECT,1)
		X.change(tc,c,EFFECT_CANNOT_BE_EFFECT_TARGET,aux.tgoval)
		X.change(tc,c,EFFECT_EXTRA_ATTACK,math.max(0,tc:GetEquipCount()-1))
	end,function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.host(chkc) end
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(X.femaleEquip,tp,LOCATION_EXTRA,0,1,nil)
			and Duel.IsExistingTarget(s.host,tp,LOCATION_MZONE,0,1,nil) end
		Duel.SelectTarget(tp,s.host,tp,LOCATION_MZONE,0,1,1,nil)
	end):SetProperty(EFFECT_FLAG_CARD_TARGET)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_GRAVE,nil,1,function(e,tp)
		local tc=X.pick(tp,Card.IsDestructable,LOCATION_ONFIELD,0,HINTMSG_DESTROY)
		if not tc or Duel.Destroy(tc,REASON_EFFECT)==0 or not Duel.IsExistingMatchingCard(s.back,tp,LOCATION_REMOVED,0,4,nil) then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g=Duel.SelectMatchingCard(tp,s.back,tp,LOCATION_REMOVED,0,4,4,nil)
		if Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==4 then
			if g:IsExists(Card.IsLocation,1,nil,LOCATION_DECK) then Duel.ShuffleDeck(tp) end
			Duel.Draw(tp,1,REASON_EFFECT)
		end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDestructable,tp,LOCATION_ONFIELD,0,1,nil)
			and Duel.IsExistingMatchingCard(s.back,tp,LOCATION_REMOVED,0,4,nil) and Duel.IsPlayerCanDraw(tp,1) end
	end,nil,X.returnCost)
end
