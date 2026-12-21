--99650 感覚遮断の落とし穴 (Sensory Deprivation Trap Hole)
local s,id=GetID()
function s.initial_effect(c)
	--① When opponent Normal or Special Summons a female monster: change to Defense Position, lock position, negate effects, cannot be material;
	--   ② At the start of each Main Phase while it remains on the field, you gain 1000 LP (penetrates Trap immunity); after 5 ticks (3 if Trap-immune), remove it from the duel
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_POSITION+CATEGORY_DISABLE+CATEGORY_RECOVER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_SUMMON_SUCCESS)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e1b)
end

function s.filter(c,opp)
	return c:IsFaceup() and c:IsControler(opp) and Era.IsFemale(c)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return eg:IsExists(s.filter,1,nil,1-tp) end
	local g=eg:Filter(s.filter,nil,1-tp)
	Duel.SetTargetCard(g)
	Duel.SetOperationInfo(0,CATEGORY_POSITION,g,#g,0,0)
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,g,#g,0,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(function(tc) return tc:IsRelateToEffect(e) and tc:IsFaceup() end,nil)
	for tc in aux.Next(g) do
		local trapImmune=tc:IsImmuneToEffect(e)
		if not trapImmune then
			if tc:IsCanChangePosition() then
				Duel.ChangePosition(tc,POS_FACEUP_DEFENSE)
			end
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_CANNOT_CHANGE_POSITION)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=e1:Clone()
			e2:SetCode(EFFECT_DISABLE)
			tc:RegisterEffect(e2)
			local e3=e1:Clone()
			e3:SetCode(EFFECT_DISABLE_EFFECT)
			tc:RegisterEffect(e3)
			Era.CannotBeMaterial(tc,c,RESET_EVENT+RESETS_STANDARD)
			Era.SetStatus(tc,ERA_FLAG_RESTRAINED)
		end
		--② Attach Main Phase drain & erasure (penetrates Trap immunity via player-level field effect)
		local fid=c:GetFieldID()
		tc:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CLIENT_HINT,1,0,aux.Stringid(id,1))
		local step=trapImmune and 40 or 20
		local ed=Effect.CreateEffect(c)
		ed:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		ed:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
		ed:SetLabel(step)
		ed:SetLabelObject(tc)
		ed:SetCondition(s.draincon)
		ed:SetOperation(s.drainop)
		Duel.RegisterEffect(ed,tp)
		Era.Trigger(c,"sensory",tc,0,c)
	end
end

function s.draincon(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetLabelObject()
	if not (tc and tc:IsLocation(LOCATION_MZONE) and tc:GetFlagEffect(id)>0) then
		e:Reset()
		return false
	end
	return true
end
function s.drainop(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetLabelObject()
	Duel.Recover(tp,1000,REASON_EFFECT)
	local prog=tc:GetFlagEffectLabel(id)+e:GetLabel()
	tc:SetFlagEffectLabel(id,prog)
	Era.Trigger(e:GetOwner(),"sensory",tc,prog,e:GetOwner())
	if prog>=100 then
		Duel.SendtoDeck(tc,nil,-2,REASON_RULE)
		e:Reset()
	end
end
