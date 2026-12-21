-- Imperial StaⱤ-vadeꓤ
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	R.handTrap(c)
	for mode=0,2 do
		local e=R.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,mode,id+mode*100000)
		e:SetProperty(EFFECT_FLAG_CARD_TARGET)
		e:SetCategory(mode==2 and CATEGORY_POSITION or CATEGORY_ATKCHANGE)
		e:SetLabel(mode)
		e:SetCost(R.handCost)
		e:SetTarget(s.target)
		e:SetOperation(s.resolve)
		c:RegisterEffect(e)
	end
end
function s.enemy(c,atk) return R.flip(c) and c:GetAttack()<=atk end
function s.candidate(c,tp,mode)
	return R.unit(c) and (mode~=2 or Duel.IsExistingMatchingCard(s.enemy,tp,0,LOCATION_MZONE,1,nil,c:GetAttack()))
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local mode=e:GetLabel()
	if chkc then return false end
	if chk==0 then return Duel.IsExistingTarget(R.master,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingTarget(s.candidate,tp,LOCATION_MZONE,0,1,nil,tp,mode) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local a=Duel.SelectTarget(tp,R.master,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,s.candidate,tp,LOCATION_MZONE,0,1,1,nil,tp,mode)
	e:SetLabelObject(a:GetFirst())
end
function s.resolve(e,tp)
	local c=e:GetHandler()
	local master=e:GetLabelObject()
	local unit=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(function(tc) return tc~=master end,nil):GetFirst()
	if not unit or not master:IsRelateToEffect(e) or not unit:IsRelateToEffect(e) or not unit:IsFaceup() or not master:IsFaceup() then return end
	local mode=e:GetLabel()
	if mode==2 then
		if Duel.IsExistingMatchingCard(s.enemy,tp,0,LOCATION_MZONE,1,nil,unit:GetAttack()) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEDOWN)
			local g=Duel.SelectMatchingCard(tp,s.enemy,tp,0,LOCATION_MZONE,1,1,nil,unit:GetAttack())
			Duel.ChangePosition(g,POS_FACEDOWN_DEFENSE)
		end
		return
	end
	local tc,source=master,unit
	if mode==1 then tc,source=unit,master end
	if tc:IsImmuneToEffect(e) then return end
	Era.Trigger(c,mode==0 and "edict_master" or "edict_unit",unit)
	Era.Trigger(c,mode==0 and "master" or "unit",unit,math.max(0,tc:GetAttack())//5)
	local boost=R.effect(c,EFFECT_TYPE_SINGLE,EFFECT_UPDATE_ATTACK)
	boost:SetValue(math.max(0,source:GetAttack())//2)
	boost:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	tc:RegisterEffect(boost)
	local guard=boost:Clone()
	if mode==0 then
		guard:SetCode(EFFECT_INDESTRUCTABLE)
		guard:SetValue(1)
	else
		guard:SetCode(EFFECT_IMMUNE_EFFECT)
		guard:SetValue(function(e,te) return te:IsActiveType(TYPE_MONSTER) and te:GetOwner()~=tc end)
	end
	tc:RegisterEffect(guard)
end
