--79624 ガールズ・スロット (Girls Slot)
local s,id=GetID()
local FEMALE_POOL={39660,39670,39490,66676,39710,39711}
local MALE_POOL={39599,39613,39650,39651,39652,39653}
function s.initial_effect(c)
	--① Quick-Play: Declare Female or Male -> SS 1 random monster of that gender from outside the Deck to opponent's field in Defense Position; optionally grant battle destruction immunity
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
	local c=e:GetHandler()
	local sel=Duel.SelectOption(tp,aux.Stringid(id,1),aux.Stringid(id,2))
	local pool=(sel==0) and FEMALE_POOL or MALE_POOL
	local idx=Duel.GetRandomNumber(1,#pool)
	local code=pool[idx]
	local grantProt=Duel.SelectYesNo(tp,aux.Stringid(id,3))
	local tc=Duel.CreateToken(1-tp,code)
	if tc and Duel.SpecialSummonStep(tc,0,tp,1-tp,true,false,POS_FACEUP_DEFENSE) then
		if grantProt then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
			e1:SetValue(1)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1,true)
		end
		Duel.SpecialSummonComplete()
		Era.Trigger(c,"slot",tc,sel,c)
	else
		Duel.SpecialSummonComplete()
	end
end
