local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local hand=Effect.CreateEffect(c)
	hand:SetType(EFFECT_TYPE_SINGLE)
	hand:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	hand:SetCondition(function(e) return M.has(0,79850) or M.has(1,79850) end)
	c:RegisterEffect(hand)
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,id,s.operation)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCost(s.cost)
	e:SetTarget(s.target)
	c:RegisterEffect(e)
	M.recoverScale(c,id+100000)
end
function s.take(tc) return tc:IsFaceup() and tc:IsControlerCanBeChanged() end
function s.flip(tc) return tc:IsFaceup() and tc:IsCanTurnSet() end
function s.release(tc,tp) return Duel.GetMZoneCount(tp,tc)>0 end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local take=Duel.CheckReleaseGroup(tp,s.release,1,nil,tp) and Duel.IsExistingTarget(s.take,tp,0,LOCATION_MZONE,1,nil)
	local flip=Duel.IsExistingTarget(s.flip,tp,0,LOCATION_MZONE,1,nil)
	if chk==0 then return take or flip end
	if take and (not flip or Duel.SelectOption(tp,aux.Stringid(id,0),aux.Stringid(id,1))==0) then
		e:SetLabel(1)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
		Duel.Release(Duel.SelectReleaseGroup(tp,s.release,1,1,nil,tp),REASON_COST)
	else e:SetLabel(0) end
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local take=e:GetLabel()==1
	local f=take and s.take or s.flip
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and f(chkc) end
	if chk==0 then return true end
	local cat=take and CATEGORY_CONTROL or CATEGORY_POSITION
	e:SetCategory(cat)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local g=Duel.SelectTarget(tp,f,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,cat,g,1,0,0)
end
function s.operation(e,tp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	if e:GetLabel()==1 then
		if Duel.GetControl(tc,tp)>0 then
			local gender=Era.BaseGender(tc)
			if gender==ERA_GENDER_FEMALE or gender==ERA_GENDER_FUTANARI then
				Era.GrantTouch(tc)
			end
			if not Era.IsFemale(tc) then return end
			local actions={"take_oral","take_breast","take_ride"}
			Era.Trigger(e:GetHandler(),actions[Duel.GetRandomNumber(1,3)],tc,3)
		end
	else
		if not tc:IsCanTurnSet() or tc:IsImmuneToEffect(e) then return end
		if Era.IsFemale(tc) then Era.Trigger(e:GetHandler(),"flip",tc,3) end
		Duel.ChangePosition(tc,POS_FACEDOWN_DEFENSE)
	end
end
