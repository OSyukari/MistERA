-- Ɽꓤ Unit VindicatoⱤꓤ
local s,id=GetID()
local R=Era.Rogue
local pool=LOCATION_DECK+LOCATION_GRAVE
function s.search(c)
	return R.rogue(c) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.initial_effect(c)
	local e=R.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,0,id)
	e:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e:SetCost(R.lockCost)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.search,tp,pool,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,pool)
	end)
	e:SetOperation(function(e,tp)
		Era.Trigger(c,"search",c)
		R.take(tp,Duel.GetMatchingGroup(s.search,tp,pool,0,nil))
	end)
	c:RegisterEffect(e)
	local f=R.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,LOCATION_MZONE,1,id+100000)
	f:SetCategory(CATEGORY_POSITION)
	f:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DELAY)
	f:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and R.flip(chkc) end
		if chk==0 then return R.count(tp,R.ready)>0 and Duel.IsExistingTarget(R.flip,tp,0,LOCATION_MZONE,1,nil) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEDOWN)
		local g=Duel.SelectTarget(tp,R.flip,tp,0,LOCATION_MZONE,1,1,nil)
		Duel.SetOperationInfo(0,CATEGORY_POSITION,g,1,0,0)
	end)
	f:SetOperation(function(e,tp)
		local tc=Duel.GetFirstTarget()
		if R.count(tp,R.ready)==0 or R.lock(c,tp,1,1)==0 then return end
		Era.Trigger(c,"suppress",c)
		if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() then Duel.ChangePosition(tc,POS_FACEDOWN_DEFENSE) end
	end)
	c:RegisterEffect(f)
end
